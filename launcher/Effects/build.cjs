const fs = require('node:fs');
const { createHash } = require('node:crypto');
const esbuild = require('esbuild');
const result = esbuild.buildSync({ entryPoints:['scene.jsx'], bundle:true, write:false, outfile:'scene.js',
  minify:true, jsx:'automatic', define:{'process.env.NODE_ENV':'"production"'}, legalComments:'inline' });
const js = result.outputFiles.find(f => f.path.endsWith('.js')).text.replace(/<\/script/gi, '<\\/script');
const css = result.outputFiles.find(f => f.path.endsWith('.css')).text;
const hash = createHash('sha256').update(js).digest('base64');
const csp = `default-src 'none'; script-src 'sha256-${hash}'; style-src 'unsafe-inline'; img-src data:; connect-src 'none'; worker-src 'none'; base-uri 'none'; form-action 'none'`;
const html = Buffer.from(`<!doctype html><meta charset="utf-8"><meta http-equiv="Content-Security-Policy" content="${csp}"><style>html,body,#root{margin:0;width:100%;height:100%;overflow:hidden}${css}</style><div id="root"></div><script>${js}</script>`);

if (process.argv.includes('--check')) {
  if (!fs.existsSync('scene.html') || !fs.readFileSync('scene.html').equals(html)) {
    console.error('scene.html est périmé : lance npm run build dans launcher/Effects');
    process.exitCode = 1;
  } else {
    console.log('scene.html est à jour.');
  }
} else {
  fs.writeFileSync('scene.html', html);
}
