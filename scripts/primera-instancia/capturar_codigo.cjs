const fs=require('node:fs');const path=require('node:path');const crypto=require('node:crypto');
const {chromium}=require(process.env.PLAYWRIGHT_MODULE||'/tmp/autotaller-ui-navegador/node_modules/playwright-core');
const carpeta='docs/primera-instancia/entrega/evidencias';
const fuentes=[
 ['strategy','integraciones/consultas-ordenes/AutoTallerPro.ConsultasOrdenes.Application/Estrategias/OrdenadorReporteR2.cs',1,30],
 ['factory','microservices/usuarios/AutoTallerPro.Usuarios.Application/Fabricas/CreadorOperacionUsuario.cs',1,32],
 ['factory-concreto','microservices/usuarios/AutoTallerPro.Usuarios.Application/Fabricas/CreadorCambiosCuenta.cs',1,20],
 ['facade','microservices/usuarios/AutoTallerPro.Usuarios.Application/Fachadas/AdministracionUsuariosFacade.cs',70,93],
 ['adapter','microservices/usuarios/AutoTallerPro.Usuarios.Infrastructure/Keycloak/KeycloakIdentidadesCliente.cs',1,40],
 ['dominio','microservices/ordenes/AutoTallerPro.Ordenes.Domain/OrdenTrabajo.cs',60,99],
 ['puertos','microservices/clientes-vehiculos/AutoTallerPro.ClientesVehiculos.Application/CasosDeUso/ValidarReferenciaSagaServicio.cs',1,39],
 ['auditoria','shared/Auditoria.Http/AuditoriaOperacionesMiddleware.cs',15,61],
 ['recuperacion','microservices/reportes/AutoTallerPro.Reportes.Infrastructure/Persistencia/InboxEventosMySql.cs',20,43]
];
const esc=s=>s.replaceAll('&','&amp;').replaceAll('<','&lt;').replaceAll('>','&gt;');
(async()=>{const b=await chromium.launch({headless:true,executablePath:process.env.CHROME_PATH||'/Applications/Google Chrome.app/Contents/MacOS/Google Chrome'});
try{const p=await b.newPage({viewport:{width:1500,height:1000}});const indice=[];
for(const [id,archivo,inicio,fin] of fuentes){const contenido=fs.readFileSync(archivo,'utf8');const lineas=contenido.split('\n').slice(inicio-1,fin);
 await p.setContent('<style>body{margin:0;background:#fff;color:#20202b;font:16px Arial}article{width:1440px;padding:24px;box-sizing:border-box}h1{font-size:22px;color:#6d28d9}p{font-size:13px}pre{font:16px/1.5 Menlo,monospace;white-space:pre-wrap;overflow-wrap:anywhere;padding:20px;background:#f6f4fb;border-left:4px solid #7c3aed}span{color:#686070}</style><article><h1>AutoTaller Pro · '+esc(id)+'</h1><p>'+esc(archivo)+'</p><pre>'+lineas.map((l,i)=>'<span>'+String(inicio+i).padStart(4)+' │ </span>'+esc(l)).join('\n')+'</pre></article>');
 await p.locator('article').screenshot({path:path.join(carpeta,'codigo-'+id+'.png')});indice.push({id,archivo,inicio,fin:Math.min(fin,contenido.split('\n').length),sha256:crypto.createHash('sha256').update(contenido).digest('hex')});}
fs.writeFileSync(path.join(carpeta,'codigo-fuentes.json'),JSON.stringify(indice,null,2));console.log('Nueve capturas vinculadas al código real.');
}finally{await b.close();}})().catch(e=>{console.error(e.message);process.exitCode=1;});
