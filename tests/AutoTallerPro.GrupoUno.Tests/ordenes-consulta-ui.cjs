const assert = require("node:assert/strict");
const { join } = require("node:path");
const [base, modulo] = process.argv.slice(2);
const { chromium } = require(modulo);

async function verificar() {
    const browser = await chromium.launch({ executablePath: process.env.P52_CHROME, headless: true });
    try {
        const pagina = await browser.newPage({ viewport: { width: 1440, height: 950 } });
        pagina.setDefaultTimeout(10000);
        const escrituras = [];
        const errores = [];
        pagina.on("request", peticion => {
            if (peticion.method() === "POST") escrituras.push(new URL(peticion.url()).searchParams.get("handler"));
        });
        pagina.on("pageerror", error => errores.push(error.message));

        await pagina.goto(new URL("/Ordenes", base).href);
        await pagina.getByRole("table", { name: "Listado de órdenes de trabajo" }).waitFor();
        assert.equal(await pagina.locator("tbody tr").count(), 6);
        assert.ok(await pagina.getByRole("button", { name: "Anular orden 3265PQR" }).evaluate(boton =>
            boton.getBoundingClientRect().right <= boton.closest(".table-container").getBoundingClientRect().right));
        if (process.env.P52_EVIDENCIA)
            await pagina.screenshot({ path: join(process.env.P52_EVIDENCIA, "p52-listado.png"), fullPage: true });

        await pagina.getByLabel("Estado", { exact: true }).selectOption("Confirmada");
        await pagina.getByLabel("Fecha de creación", { exact: true }).fill("2026-12-04");
        await pagina.locator("#ordenes-autocompletado input[type=search]").fill("3265");
        await pagina.getByRole("option", { name: /3265PQR/ }).click();
        await pagina.waitForURL(url => url.searchParams.get("OrdenSeleccionadaId")?.length === 36);
        const antes = new URL(pagina.url()).searchParams;
        await Promise.all([
            pagina.waitForNavigation(),
            pagina.getByRole("button", { name: "Refrescar", exact: true }).click()
        ]);
        const despues = new URL(pagina.url()).searchParams;
        for (const campo of ["Estado", "Fecha", "TerminoBusqueda", "OrdenSeleccionadaId"])
            assert.equal(despues.get(campo), antes.get(campo));
        assert.equal(await pagina.locator("tbody tr").count(), 1);

        const botonVer = pagina.getByRole("button", { name: "Ver orden 3265PQR" });
        await botonVer.click();
        const detalle = pagina.getByRole("dialog", { name: "Detalle de la orden" });
        await detalle.getByText("Lavado de prueba", { exact: true }).waitFor();
        assert.equal(await detalle.locator("input, form, select, textarea").count(), 0);
        assert.match(await detalle.innerText(), /31,25/);
        if (process.env.P52_EVIDENCIA)
            await pagina.screenshot({ path: join(process.env.P52_EVIDENCIA, "p52-detalle.png") });
        await pagina.keyboard.press("Escape");
        await detalle.waitFor({ state: "hidden" });
        assert.ok(await botonVer.evaluate(boton => document.activeElement === boton));

        const destinoSesion = new URL("/Cuenta/ErrorSesion?origen=detalle-automatico", base).href;
        const rutaDetalle = url => url.searchParams.get("handler") === "Detalle";
        let siguioRedireccion = false;
        await pagina.route(destinoSesion, ruta => {
            siguioRedireccion = true;
            return ruta.fulfill({ status: 200, contentType: "text/html", body: "<p>Inicio de sesión</p>" });
        });
        await pagina.route(rutaDetalle, ruta => ruta.fulfill({ status: 302, headers: { location: destinoSesion } }));
        await botonVer.click();
        await detalle.getByText("Tu sesión venció o no tienes permiso para consultar órdenes.").waitFor();
        assert.equal(siguioRedireccion, false);
        await pagina.keyboard.press("Escape");
        await pagina.unroute(rutaDetalle);
        await pagina.unroute(destinoSesion);

        await pagina.getByLabel("Estado", { exact: true }).selectOption("");
        await Promise.all([
            pagina.waitForNavigation(),
            pagina.getByRole("button", { name: "Aplicar filtros" }).click()
        ]);

        const botonAnular = pagina.getByRole("button", { name: "Anular orden 3265PQR" });
        const confirmar = pagina.getByRole("dialog", { name: "Anular orden" });
        await botonAnular.click();
        await confirmar.waitFor();
        if (process.env.P52_EVIDENCIA)
            await pagina.screenshot({ path: join(process.env.P52_EVIDENCIA, "p52-anulacion.png") });
        await confirmar.getByRole("button", { name: "Conservar orden" }).click();
        await confirmar.waitFor({ state: "hidden" });
        assert.deepEqual(escrituras, []);

        await botonAnular.click();
        await Promise.all([
            pagina.waitForNavigation(),
            confirmar.getByRole("button", { name: "Confirmar anulación" }).click()
        ]);
        await pagina.locator("tbody").getByText("Anulando", { exact: true }).waitFor();
        assert.equal(await pagina.locator("tbody").getByText("Anulada", { exact: true }).count(), 0);
        assert.deepEqual(escrituras, ["Anular"]);

        await pagina.setViewportSize({ width: 390, height: 844 });
        assert.ok(await pagina.evaluate(() => document.documentElement.scrollWidth <= innerWidth));
        if (process.env.P52_EVIDENCIA)
            await pagina.screenshot({ path: join(process.env.P52_EVIDENCIA, "p52-listado-movil.png"), fullPage: true });
        await botonVer.click();
        await detalle.getByText("Lavado de prueba", { exact: true }).waitFor();
        assert.ok(await detalle.evaluate(dialogo => {
            const rect = dialogo.getBoundingClientRect();
            return rect.left >= 0 && rect.right <= innerWidth;
        }));
        if (process.env.P52_EVIDENCIA)
            await pagina.screenshot({ path: join(process.env.P52_EVIDENCIA, "p52-detalle-movil.png") });
        assert.deepEqual(errores, []);
    } finally {
        await browser.close();
    }
}

verificar().catch(error => {
    console.error(error);
    process.exitCode = 1;
});
