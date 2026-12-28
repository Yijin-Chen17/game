# A frame limit can end Godot before the asynchronous operation finishes.
BEGIN {
    if (mode == "capture") {
        if (task !~ /^capture(-[a-z0-9]+)*$/) failed = 1
        expectedShot = "TIDE_CAPTURE prototype" substr(task, 8) ".png Ok"
    }
    if (mode == "audit-ui") {
        while ((getline row < "tests/ui-markers.expected") > 0) markers[++markerCount] = row
    }
    if (mode == "smoke") {
        while ((getline row < "tests/smoke.expected") > 0) routes[++routeCount] = row
        while ((getline row < "tests/smoke-markers.expected") > 0) markers[++markerCount] = row
    }
}
{ print }
mode == "smoke" && /^SMOKE / {
    if ($0 != routes[++routeSeen]) failed = 1
}
mode == "smoke" && /^TIDE_.*SMOKE/ {
    if ($0 != markers[++markerSeen]) failed = 1
}
/^(ERROR:|SCRIPT ERROR:)/ { failed = 1 }
mode == "audit-ui" && /^AUDIT_[A-Z0-9_]+_OK( |$)/ {
    if (completed || $1 != markers[++markerSeen]) failed = 1
}
mode == "audit-ui" && /^AUDIT_SUMMARY/ {
    if ($0 !~ /^AUDIT_SUMMARY checked=[1-9][0-9]* blocked=0 tiny=0 overlaps=0$/) failed = 1
    completed++
}
mode == "capture" && /^TIDE_CAPTURE/ {
    if ($0 != expectedShot) failed = 1
    completed++
}
END {
    if (mode == "smoke") {
        if (routeSeen != routeCount || markerSeen != markerCount || !routeSeen || !markerSeen) {
            print "Incomplete smoke run: " routeSeen "/" routeCount " routes, " markerSeen "/" markerCount " markers" > "/dev/stderr"
            failed = 1
        }
        completed = 1
    }
    if (mode == "audit-ui" && (!markerSeen || markerSeen != markerCount)) {
        print "Incomplete UI audit: " markerSeen "/" markerCount " interaction markers" > "/dev/stderr"
        failed = 1
    }
    if (failed || completed != 1) {
        print "Godot " mode " failed or missing completion marker" > "/dev/stderr"
        exit 1
    }
}
