const assert = require("node:assert/strict");
const { join } = require("node:path");
const [base, modulo, ordenId] = process.argv.slice(2);
const { chromium } = require(modulo);

async function verificar() {
    const navegador = await chromium.launch({ executablePath: process.env.P53_CHROME, headless: true });
    try {
        for (const ancho of [1440, 390]) {
            const pagina = await navegador.newPage({ viewport: { width: ancho, height: 900 }, acceptDownloads: true });
            pagina.setDefaultTimeout(10000);
            const errores = [];
            pagina.on("pageerror", error => errores.push(error.message));
            const evidencia = async nombre => {
                if (process.env.P53_EVIDENCIA)
                    await pagina.screenshot({ path: join(process.env.P53_EVIDENCIA, `p53-${nombre}-${ancho}.png`), fullPage: true });
            };
            const ir = ruta => pagina.goto(new URL(ruta, base).href);

            await ir("/Reportes");
            await pagina.getByRole("heading", { name: "Centro de Reportes" }).waitFor();
            await evidencia("centro");
            await pagina.getByRole("link", { name: "Ver reporte de órdenes" }).click();
            await pagina.getByRole("table").waitFor();
            await pagina.getByLabel("Fecha desde").fill("2026-12-01");
            await pagina.getByLabel("Fecha hasta").fill("2026-12-05");
            const consulta = pagina.waitForResponse(resp => {
                const url = new URL(resp.url());
                return url.searchParams.get("handler") === "Resultados" && url.searchParams.get("Ordenar") === "total";
            });
            await pagina.getByLabel("Ordenar por").selectOption("total");
            assert.equal((await consulta).status(), 200);
            await pagina.getByRole("table").waitFor();
            assert.equal(await pagina.locator("tbody tr").count(), 2);
            assert.equal(new URL(pagina.url()).searchParams.get("Ordenar"), "total");
            await evidencia("r2");
            await pagina.getByRole("link", { name: "Servicios", exact: true }).click();
            await pagina.getByRole("heading", { name: "Importe por categoría de servicio" }).waitFor();
            assert.equal(await pagina.locator(".grafico-relleno").count(), 2);
            assert.equal(await pagina.locator(".grafico-relleno").last().evaluate(barra => barra.style.width), "33.33%");
            assert.ok(await pagina.evaluate(() => document.documentElement.scrollWidth <= innerWidth));
            await evidencia("r3");

            await ir(`/Ordenes/Comprobante?id=${ordenId}`);
            await pagina.getByText("Comprobante disponible.").waitFor();
            const abrir = pagina.getByRole("link", { name: "Abrir en otra pestaña" });
            await abrir.waitFor();
            assert.equal(await abrir.getAttribute("target"), "_blank");
            assert.match(await pagina.locator("[data-comprobante-marco]").getAttribute("src"), /^blob:/);
            const nuevaPestana = pagina.waitForEvent("popup");
            await abrir.click();
            const documento = await nuevaPestana;
            await documento.waitForURL(url => url.searchParams.get("handler") === "Archivo");
            await documento.close();
            const descarga = pagina.waitForEvent("download");
            await pagina.getByRole("link", { name: "Descargar PDF" }).click();
            assert.equal((await descarga).suggestedFilename(), `comprobante-${ordenId}.pdf`);
            await evidencia("r1");

            for (const [codigo, mensaje] of [
                [202, "El comprobante está pendiente de generación."],
                [404, "No existe un comprobante para esta orden."],
                [503, "El servicio de comprobantes no está disponible en este momento."]
            ]) {
                const ruta = url => url.searchParams.get("handler") === "Archivo";
                await pagina.route(ruta, r => r.fulfill({ status: codigo }));
                await pagina.reload();
                await pagina.getByText(mensaje).waitFor();
                assert.ok(await pagina.locator("[data-comprobante-marco]").isHidden());
                assert.ok(await abrir.isHidden());
                await pagina.unroute(ruta);
            }
            assert.deepEqual(errores, []);
            await pagina.close();
        }
    } finally {
        await navegador.close();
    }
}

verificar().catch(error => {
    process.stderr.write(String(error.stack || error));
    process.exitCode = 1;
});
