// Single-file preview, including all four original PNGs for offline use.
import {readFileSync as read,writeFileSync as write} from 'node:fs';
const local=file=>new URL(file,import.meta.url);
const file=name=>read(local(name),'utf8');
const images=new Map();
const styles=file('style.css').replace(/url\((\.\.\/\.\.\/content\/art\/(\w+)\.png)\)/g,(_,name,stem)=>{
 const key='--png-'+stem;
 images.set(key,'url(data:image/png;base64,'+read(local(name)).toString('base64')+')');
 return 'var('+key+')';
});
const css=':root{'+Array.from(images,([k,v])=>k+':'+v+';').join('')+'}'+styles;
const bundle=file('index.html').replace('<link rel="stylesheet" href="style.css">',()=>'<style>'+css+'</style>').replace(/<script src="(\w+.js)"><\/script>/g,(_,name)=>'<script>'+file(name)+'</script>');
write(local('潮汐1936-界面预览.html'),bundle);
