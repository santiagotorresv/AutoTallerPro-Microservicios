const fs=require('node:fs');const path=require('node:path');const {pathToFileURL}=require('node:url');
const {chromium}=require(process.env.PLAYWRIGHT_MODULE||'/tmp/autotaller-ui-navegador/node_modules/playwright-core');
(async()=>{const b=await chromium.launch({headless:true,executablePath:process.env.CHROME_PATH||'/Applications/Google Chrome.app/Contents/MacOS/Google Chrome',args:['--allow-file-access-from-files']});
try{const p=await b.newPage();const dir=path.resolve('docs/primera-instancia/entrega');await p.goto(pathToFileURL(path.join(dir,'informe.html')).href);await p.evaluate(()=>Promise.all([...document.images].map(i=>i.decode())));
 await p.pdf({path:path.join(dir,'Informe_Primera_Instancia_AutoTallerPro.pdf'),format:'A4',printBackground:true,preferCSSPageSize:true,displayHeaderFooter:true,headerTemplate:'<span></span>',footerTemplate:'<div style="font-size:8px;width:100%;text-align:center;color:#666">AutoTaller Pro · Grupo 1 · <span class="pageNumber"></span> / <span class="totalPages"></span></div>'});
 console.log('PDF del informe generado.');}finally{await b.close();}})().catch(e=>{console.error(e.message);process.exitCode=1;});
