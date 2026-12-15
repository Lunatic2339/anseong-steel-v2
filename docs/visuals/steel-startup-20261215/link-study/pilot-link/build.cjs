const fs=require("node:fs"),path=require("node:path"),es=require("esbuild");
const src=path.resolve("docs/visuals/steel-startup-20261215/link-study/pilot-link");
const result=es.buildSync({entryPoints:[path.join(src,'scene.js')],bundle:true,write:false,format:'iife',target:'es2020',minify:true,define:{ARM_DATA:JSON.stringify(fs.readFileSync('Game/Logs/PilotLink1215/arms.bin').toString('base64')),TEX_URL:JSON.stringify('data:image/jpeg;base64,'+require('node:child_process').execFileSync('ffmpeg',['-v','error','-i','Game/Logs/PilotLink1215/albedo.png','-frames:v','1','-q:v','2','-pix_fmt','yuvj444p','-f','image2pipe','-c:v','mjpeg','-'],{maxBuffer:16777216,windowsHide:true}).toString('base64'))},nodePaths:[path.resolve(path.dirname(require.resolve("three")),"../..")]});
const lic=fs.readFileSync(path.resolve(path.dirname(require.resolve('three')),'../LICENSE'),'utf8');
const html=fs.readFileSync(path.join(src,'source.html'),'utf8').replace('/*SCRIPT*/',()=>result.outputFiles[0].text.replaceAll('</script','<\\/script'));
fs.writeFileSync(path.join(src,'index.html'),html+'\n<!-- Three.js r162\n'+lic+'\n-->');
