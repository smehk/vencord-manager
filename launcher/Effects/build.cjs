const fs = require('node:fs');
const esbuild = require('esbuild');
const result = esbuild.buildSync({ entryPoints:['scene.jsx'], bundle:true, write:false, outfile:'scene.js',
  minify:true, jsx:'automatic', define:{'process.env.NODE_ENV':'"production"'}, legalComments:'inline' });
const js = result.outputFiles.find(f => f.path.endsWith('.js')).text.replace(/<\/script/gi, '<\\/script');
const css = result.outputFiles.find(f => f.path.endsWith('.css')).text;
fs.writeFileSync('scene.html', '<!doctype html><meta charset="utf-8"><meta http-equiv="Content-Security-Policy" content="default-src \'none\'; script-src \'unsafe-inline\'; style-src \'unsafe-inline\'; img-src data:"><style>html,body,#root{margin:0;width:100%;height:100%;overflow:hidden}'+css+'</style><div id="root"></div><script>'+js+'</script>');
