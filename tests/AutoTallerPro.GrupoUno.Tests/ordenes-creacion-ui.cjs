const assert = require("node:assert/strict");
const { join } = require("node:path");
const [base, modulo] = process.argv.slice(2);
const { chromium } = require(modulo);

async function elegir(pagina, buscador, termino, nombre) {
    await pagina.locator(`#${buscador} input[type=search]`).fill(termino);
    await pagina.getByRole("option", { name: nombre }).click();
}

async function verificar() {
    const browser = await chromium.launch({
        executablePath: process.env.P51_CHROME,
        headless: true
    });
    try {
        const pagina = await browser.newPage({ viewport: { width: 1440, height: 900 } });
        pagina.setDefaultTimeout(10000);
        const escrituras = [];
        const errores = [];
        pagina.on("request", peticion => {
            if (peticion.method() === "POST") escrituras.push(new URL(peticion.url()).searchParams.get("handler"));
        });
        pagina.on("pageerror", error => errores.push(error.message));
        await pagina.goto(new URL("/Ordenes/Crear", base).href);
        const revisar = pagina.getByRole("button", { name: "Revisar y confirmar orden" });
        await revisar.click();
        assert.match(await pagina.locator("#orden-confirmacion-error").innerText(), /al menos un servicio/);

        await elegir(pagina, "orden-vehiculo", "5432", /5432VBN/);
        await pagina.getByText(/Toyota Yaris · Propietaria P5/).waitFor();
        assert.match(await pagina.locator("#orden-vehiculo [data-autocompletado-id]").inputValue(),
            /^[0-9a-f-]{36}$/i);

        await elegir(pagina, "orden-mecanico", "Ana", /Ana López/);
        assert.match(await pagina.locator("#orden-mecanico [data-autocompletado-id]").inputValue(),
            /^[0-9a-f]{24}$/i);

        const agregar = pagina.getByRole("button", { name: "Agregar servicio" });
        await elegir(pagina, "orden-servicio", "Afinado", /Afinado P5/);
        await agregar.click();
        const linea = pagina.locator("[data-servicio-seleccionado]");
        assert.match(await linea.getAttribute("data-servicio-id"), /^[0-9a-f-]{36}$/i);
        await linea.locator("input[type=number]").fill("3");
        const total = pagina.locator("[data-total-estimado]");
        assert.equal((await total.innerText()).replace(/\D/g, ""), "37650");
        await linea.getByRole("button", { name: "Quitar Afinado P5" }).click();
        assert.equal(await linea.count(), 0);
        assert.equal((await total.innerText()).replace(/\D/g, ""), "000");

        await elegir(pagina, "orden-servicio", "Afinado", /Afinado P5/);
        await agregar.click();
        await linea.locator("input[type=number]").fill("2");
        await revisar.click();
        const dialogo = pagina.getByRole("dialog", { name: "Confirmar orden" });
        await dialogo.waitFor();
        if (process.env.P51_EVIDENCIA)
            await pagina.screenshot({ path: join(process.env.P51_EVIDENCIA, "p51-confirmacion.png") });
        await dialogo.getByRole("button", { name: "Seguir revisando" }).click();
        await dialogo.waitFor({ state: "hidden" });
        assert.equal(await linea.locator("input[type=number]").inputValue(), "2");
        assert.deepEqual(escrituras, []);

        await elegir(pagina, "orden-servicio", "Balanceo", /Balanceo P5/);
        await pagina.getByRole("button", { name: "Nuevo vehículo" }).click();
        await pagina.waitForURL("**/Ordenes/Vehiculo?*");
        await pagina.getByRole("link", { name: "Cancelar" }).click();
        await pagina.waitForURL("**/Ordenes/Crear?*");
        assert.equal(await linea.locator("input[type=number]").inputValue(), "2");
        assert.equal((await total.innerText()).replace(/\D/g, ""), "25100");
        await pagina.locator("#orden-servicio-elegido").getByText("Balanceo P5").waitFor();
        assert.deepEqual(escrituras, ["NuevoVehiculo"]);

        if (process.env.P51_EVIDENCIA)
            await pagina.screenshot({ path: join(process.env.P51_EVIDENCIA, "p51-formulario.png"), fullPage: true });

        await pagina.setViewportSize({ width: 390, height: 844 });
        if (process.env.P51_EVIDENCIA)
            await pagina.screenshot({ path: join(process.env.P51_EVIDENCIA, "p51-movil.png"), fullPage: true });
        assert.ok(await pagina.evaluate(() => document.documentElement.scrollWidth <= window.innerWidth));
        assert.ok(await pagina.locator(".ordenes-flujo").evaluate(nav => {
            const borde = nav.getBoundingClientRect();
            return [...nav.querySelectorAll("strong")].every(texto => {
                const posicion = texto.getBoundingClientRect();
                return posicion.left >= borde.left && posicion.right <= borde.right;
            });
        }));

        const destinoSesion = new URL("/Cuenta/ErrorSesion?origen=busqueda-automatica", base).href;
        let siguioRedireccion = false;
        await pagina.route(destinoSesion, ruta => {
            siguioRedireccion = true;
            return ruta.fulfill({ status: 200, contentType: "text/html", body: "<p>Inicio de sesión</p>" });
        });
        await pagina.route(url => url.searchParams.get("handler") === "VehiculoSeleccionado",
            ruta => ruta.fulfill({ status: 302, headers: { location: destinoSesion } }));
        await elegir(pagina, "orden-vehiculo", "5432", /5432VBN/);
        await pagina.getByText("Tu sesión venció o no tienes permiso para consultar el propietario.", { exact: true }).waitFor();
        await pagina.route(url => url.searchParams.get("handler") === "SugerenciasVehiculos",
            ruta => ruta.fulfill({ status: 302, headers: { location: destinoSesion } }));
        await pagina.locator("#orden-vehiculo input[type=search]").fill("991");
        await pagina.locator("#orden-vehiculo").getByText("Tu sesión venció o no tienes permiso para realizar esta búsqueda.").waitFor();
        assert.equal(siguioRedireccion, false);
        assert.deepEqual(escrituras, ["NuevoVehiculo"]);
        assert.deepEqual(errores, []);
    } finally {
        await browser.close();
    }
}

verificar().catch(error => {
    console.error(error);
    process.exitCode = 1;
});
