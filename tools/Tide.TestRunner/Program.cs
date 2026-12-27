using System.Reflection;
using Xunit;

// Lightweight in-process xUnit runner (zero TCP loopback sockets — works reliably inside strict sandboxes).
var asmPath = args.Length > 0
    ? Path.GetFullPath(args[0])
    : Path.Combine(AppContext.BaseDirectory, "Tide.Tests.dll");

var asm = Assembly.LoadFrom(asmPath);
// Ensure content/ relative to AppContext.BaseDirectory matches Tide.Tests output directory.
var types = asm.GetExportedTypes()
    .Where(t => t.IsClass && !t.IsAbstract)
    .OrderBy(t => t.FullName, StringComparer.Ordinal)
    .ToArray();

int passed = 0;
int failed = 0;
var failures = new List<string>();
var swTotal = System.Diagnostics.Stopwatch.StartNew();

foreach (var type in types)
{
    var methods = type.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static)
        .Where(m => m.GetCustomAttribute<FactAttribute>() != null || m.GetCustomAttribute<TheoryAttribute>() != null)
        .OrderBy(m => m.Name, StringComparer.Ordinal)
        .ToArray();
    if (methods.Length == 0) continue;

    foreach (var method in methods)
    {
        var factAttr = method.GetCustomAttribute<FactAttribute>();
        var theoryAttr = method.GetCustomAttribute<TheoryAttribute>();
        if (factAttr?.Skip != null || theoryAttr?.Skip != null) continue;

        if (theoryAttr != null)
        {
            var inlineRows = method.GetCustomAttributes<InlineDataAttribute>().ToArray();
            var memberRows = GetMemberDataRows(type, method);
            var allRows = inlineRows.Select(r => r.GetData(method).FirstOrDefault() ?? Array.Empty<object?>())
                .Concat(memberRows)
                .ToArray();

            int rowIdx = 0;
            foreach (var row in allRows)
            {
                rowIdx++;
                string label = $"{type.Name}.{method.Name}[{rowIdx}]";
                RunCase(type, method, row, label);
            }
        }
        else
        {
            RunCase(type, method, Array.Empty<object?>(), $"{type.Name}.{method.Name}");
        }
    }
}

swTotal.Stop();
Console.WriteLine($"INPROC_XUNIT Passed: {passed}, Failed: {failed}, Total: {passed + failed}, Time: {swTotal.ElapsedMilliseconds}ms");
if (failures.Count > 0)
{
    Console.Error.WriteLine("--- FAILURES ---");
    foreach (var f in failures) Console.Error.WriteLine(f);
    return 1;
}
return 0;

void RunCase(Type type, MethodInfo method, object?[] parameters, string label)
{
    object? instance = null;
    try
    {
        if (!method.IsStatic)
            instance = Activator.CreateInstance(type);

        var result = method.Invoke(instance, parameters);
        if (result is Task task)
            task.GetAwaiter().GetResult();

        passed++;
    }
    catch (TargetInvocationException tie)
    {
        failed++;
        var inner = tie.InnerException ?? tie;
        failures.Add($"[FAIL] {label}: {inner.GetType().Name}: {inner.Message}\n{inner.StackTrace}");
    }
    catch (Exception ex)
    {
        failed++;
        failures.Add($"[FAIL] {label}: {ex.GetType().Name}: {ex.Message}\n{ex.StackTrace}");
    }
    finally
    {
        if (instance is IDisposable disp)
            disp.Dispose();
    }
}

static IEnumerable<object?[]> GetMemberDataRows(Type type, MethodInfo method)
{
    foreach (var attr in method.GetCustomAttributes<MemberDataAttribute>())
    {
        var memberType = attr.MemberType ?? type;
        var data = attr.GetData(method);
        if (data != null)
        {
            foreach (var row in data)
                yield return row;
        }
    }
}
