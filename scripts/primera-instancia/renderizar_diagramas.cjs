const fs=require('node:fs');const path=require('node:path');const {pathToFileURL}=require('node:url');
const dir=path.resolve('docs/primera-instancia/entrega');
const {chromium}=require(process.env.PLAYWRIGHT_MODULE||'/tmp/autotaller-ui-navegador/node_modules/playwright-core');
(async()=>{const browser=await chromium.launch({executablePath:process.env.CHROME_PATH||'/Applications/Google Chrome.app/Contents/MacOS/Google Chrome',headless:true,args:['--allow-file-access-from-files']});
try{
 const mermaid=pathToFileURL(path.resolve(process.env.MERMAID_MODULE||'/tmp/autotaller-documentacion-node/node_modules/mermaid/dist/mermaid.esm.min.mjs')).href;
 const temporal=path.resolve('tmp/docker-local/render-diagramas.html');fs.writeFileSync(temporal,'<!doctype html><html><body style="margin:0;background:white"><main></main></body></html>');
 const page=await browser.newPage({viewport:{width:1600,height:1100},deviceScaleFactor:1});await page.goto(pathToFileURL(temporal).href);
 await page.evaluate(async u=>{const m=await import(u);window.mermaid=m.default;window.mermaid.initialize({startOnLoad:false,securityLevel:'strict',theme:'base',themeVariables:{primaryColor:'#ede9fe',primaryTextColor:'#201835',primaryBorderColor:'#7c3aed',lineColor:'#655779',fontFamily:'Arial',fontSize:'16px'},flowchart:{htmlLabels:true,useMaxWidth:false},er:{useMaxWidth:false},sequence:{useMaxWidth:false}});},mermaid);
 for(const f of JSON.parse(fs.readFileSync(path.join(dir,'figuras.json'),'utf8'))){
  const code=fs.readFileSync(path.join(dir,'diagramas',f.id+'.mmd'),'utf8');
  const svg=await page.evaluate(async({code,id})=>{const {svg}=await window.mermaid.render('figura',code);document.querySelector('main').innerHTML=svg;return new XMLSerializer().serializeToString(document.querySelector('main svg'));},{code,id:f.id});
  fs.writeFileSync(path.join(dir,'diagramas',f.id+'.svg'),svg);
  await page.locator('main svg').screenshot({path:path.join(dir,'diagramas',f.id+'.png')});console.log(f.id+' renderizado');
 }
}finally{await browser.close();}})().catch(e=>{console.error(e.message.slice(0,1600));process.exitCode=1;});
