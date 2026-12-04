const { existsSync, readFileSync } = require('node:fs');
const { join } = require('node:path');
const { parseEnv } = require('node:util');

const realm = JSON.parse(readFileSync(join(__dirname, 'autotaller-realm.json'), 'utf8'));
const definicion = realm.clients.find(client => client.clientId === 'autotaller-usuarios-api');
const socio = 'p43-cuenta-tecnica';
const gmail = { host: 'smtp.gmail.com', port: '587', auth: 'true', authType: 'basic', ssl: 'false',
    starttls: 'true', fromDisplayName: realm.smtpServer.fromDisplayName };

class ErrorConfiguracion extends Error {}

function exigir(condicion, mensaje) {
    if (!condicion) throw new ErrorConfiguracion(mensaje);
}

function iguales(a = [], b = []) {
    return JSON.stringify([...a].sort()) === JSON.stringify([...b].sort());
}

async function configurar() {
    const [, , operacion, modo, direccionSmtp] = process.argv;
    const smtp = operacion === '--smtp';
    const tema = operacion === '--tema';
    exigir(!smtp || (['estado', 'gmail', 'mailpit'].includes(modo) && process.argv.length <= 5),
        'Usa --smtp estado, --smtp gmail o --smtp mailpit.');
    exigir(!tema || process.argv.length <= 4, 'Usa --tema con la URL de Keycloak como argumento opcional.');
    const archivo = existsSync('.env') ? parseEnv(readFileSync('.env', 'utf8')) : {};
    const local = { ...archivo, ...process.env };
    const smtpServer = smtp && modo === 'gmail' ? prepararGmail(local) : realm.smtpServer;
    exigir(local.KEYCLOAK_BOOTSTRAP_ADMIN_USERNAME && local.KEYCLOAK_BOOTSTRAP_ADMIN_PASSWORD,
        'Completa las credenciales administrativas locales de Keycloak.');
    const direccion = smtp ? direccionSmtp : tema ? modo : operacion;
    const url = new URL(direccion ?? ('http://127.0.0.1:' + (local.KEYCLOAK_PORT || 8180)));
    exigir(!url.username && !url.password && !url.search && !url.hash &&
        (url.protocol === 'https:' || (url.protocol === 'http:' && ['127.0.0.1', 'localhost', '[::1]'].includes(url.hostname))),
        'Usa HTTPS o HTTP en loopback.');
    const base = url.href.replace(/\/+$/, '');
    const tokenResponse = await fetch(base + '/realms/master/protocol/openid-connect/token', {
        method: 'POST',
        redirect: 'error',
        signal: AbortSignal.timeout(20000),
        body: new URLSearchParams({
            grant_type: 'password', client_id: 'admin-cli',
            username: local.KEYCLOAK_BOOTSTRAP_ADMIN_USERNAME, password: local.KEYCLOAK_BOOTSTRAP_ADMIN_PASSWORD
        })
    });
    exigir(tokenResponse.status === 200, 'Autenticación administrativa HTTP ' + tokenResponse.status);
    const { access_token: token } = await tokenResponse.json();
    const raiz = base + '/admin/realms/' + realm.realm;

    async function solicitar(ruta, metodo = 'GET', datos, esperados = [200], baseSolicitud = raiz) {
        const respuesta = await fetch(baseSolicitud + ruta, {
            method: metodo, redirect: 'error', signal: AbortSignal.timeout(20000),
            headers: { Authorization: 'Bearer ' + token, 'Content-Type': 'application/json' },
            ...(datos === undefined ? {} : { body: JSON.stringify(datos) })
        });
        exigir(esperados.includes(respuesta.status), metodo + ' ' + ruta + ' devolvió HTTP ' + respuesta.status);
        return respuesta;
    }
    const leer = async ruta => (await solicitar(ruta)).json();
    const buscarCliente = async id => {
        const clientes = await leer('/clients?clientId=' + encodeURIComponent(id));
        exigir(clientes.length < 2, 'Cliente ambiguo: ' + id);
        return clientes[0];
    };
    if (tema) {
        const info = await (await solicitar('/admin/serverinfo', 'GET', undefined, [200], base)).json();
        exigir(info.themes?.login?.some(actual => actual.name === realm.loginTheme),
            'Keycloak no encontró el tema de login. Comprueba el montaje de Compose.');
        const configuracion = {
            loginTheme: realm.loginTheme,
            internationalizationEnabled: realm.internationalizationEnabled,
            supportedLocales: realm.supportedLocales,
            defaultLocale: realm.defaultLocale
        };
        const coincide = actual => actual.loginTheme === configuracion.loginTheme
            && actual.internationalizationEnabled === configuracion.internationalizationEnabled
            && iguales(actual.supportedLocales, configuracion.supportedLocales)
            && actual.defaultLocale === configuracion.defaultLocale;
        if (!coincide(await leer(''))) await solicitar('', 'PUT', configuracion, [204]);
        exigir(coincide(await leer('')), 'Keycloak no confirmó el tema y el idioma solicitados.');
        const cliente = await buscarCliente('autotaller-frontend');
        exigir(cliente?.enabled, 'El cliente del Frontend debe estar habilitado.');
        const destino = realm.clients.find(actual => actual.clientId === cliente.clientId).redirectUris
            .find(uri => new URL(uri).pathname === '/');
        const rutaCliente = '/clients/' + cliente.id;
        const redirecciones = cliente.redirectUris ?? [];
        if (!redirecciones.includes(destino)) {
            await solicitar(rutaCliente, 'PUT', { redirectUris: [...redirecciones, destino] }, [204]);
        }
        exigir((await leer(rutaCliente)).redirectUris?.includes(destino), 'Keycloak no confirmó el retorno de las invitaciones.');
        console.log('Retorno de invitaciones habilitado para AutoTaller Pro.');
        console.log('Tema de inicio de sesión activo: ' + realm.loginTheme + ' (' + realm.defaultLocale + ').');
        return;
    }
    if (smtp) {
        if (modo !== 'estado') await solicitar('', 'PUT', { smtpServer }, [204]);
        const { smtpServer: activo } = await leer('');
        const modoActivo = identificarSmtp(activo);
        if (modo !== 'estado') {
            const camposVerificables = Object.entries(smtpServer).filter(([campo]) => campo !== 'password');
            exigir(modoActivo === modo && camposVerificables.every(([campo, valor]) => activo[campo] === valor),
                'Keycloak no confirmó la configuración SMTP solicitada.');
        }
        console.log('SMTP activo en ' + realm.realm + ' · ' + modoActivo);
        return;
    }

    const crear = (ruta, datos) => solicitar(ruta, 'POST', datos, [201]);
    const escribir = (ruta, metodo, datos) => solicitar(ruta, metodo, datos, [204]);

    if (!(await leer('')).adminPermissionsEnabled) {
        await escribir('', 'PUT', { adminPermissionsEnabled: true });
    }
    let cliente = await buscarCliente(definicion.clientId);
    if (!cliente) {
        await crear('/clients', definicion);
        cliente = await buscarCliente(definicion.clientId);
    }
    for (const campo of ['enabled', 'protocol', 'publicClient', 'clientAuthenticatorType', 'standardFlowEnabled',
        'implicitFlowEnabled', 'directAccessGrantsEnabled', 'serviceAccountsEnabled', 'fullScopeAllowed']) {
        exigir(cliente[campo] === definicion[campo], 'Revisa el campo existente ' + campo + ' del cliente técnico.');
    }
    exigir(!cliente.redirectUris?.length && !cliente.webOrigins?.length, 'El cliente tiene redirecciones u orígenes web.');
    const rutaCliente = '/clients/' + cliente.id;
    const { defaultClientScopes: todos } = definicion;
    const [defaults, opcionales] = await Promise.all([
        leer(rutaCliente + '/default-client-scopes'), leer(rutaCliente + '/optional-client-scopes')
    ]);
    for (const scope of defaults.filter(scope => !todos.includes(scope.name))) {
        await escribir(rutaCliente + '/default-client-scopes/' + scope.id, 'DELETE');
    }
    for (const scope of opcionales) await escribir(rutaCliente + '/optional-client-scopes/' + scope.id, 'DELETE');
    const scopes = await leer('/client-scopes');
    for (const nombre of todos.filter(scope => !defaults.some(actual => actual.name === scope))) {
        const scope = scopes.find(scope => scope.name === nombre);
        exigir(scope, 'No se encontró el scope nativo ' + nombre);
        await escribir(rutaCliente + '/default-client-scopes/' + scope.id, 'PUT');
    }

    const cuenta = await leer(rutaCliente + '/service-account-user');
    const gestion = await buscarCliente('realm-management');
    const rutaGestion = '/clients/' + gestion.id;
    const query = await leer(rutaGestion + '/roles/query-users');
    const rutaCuenta = '/users/' + cuenta.id + '/role-mappings';
    for (const ruta of [rutaCuenta, rutaCliente + '/scope-mappings']) {
        const mapeos = await leer(ruta);
        exigir((mapeos.realmMappings ?? []).every(rol => rol.name === 'default-roles-' + realm.realm)
            && Object.entries(mapeos.clientMappings ?? {}).every(([id, mapeo]) =>
                id === 'realm-management' && mapeo.mappings.every(rol => rol.id === query.id)),
        'Hay roles adicionales en la cuenta técnica o en su alcance.');
    }
    const efectivos = await leer(rutaCuenta + '/realm/composite');
    exigir(!efectivos.some(rol => ['Administrador', 'Recepcionista'].includes(rol.name)),
        'La cuenta técnica tiene roles de negocio efectivos.');
    for (const ruta of [rutaCuenta + '/clients/' + gestion.id, rutaCliente + '/scope-mappings/clients/' + gestion.id]) {
        if (!(await leer(ruta)).some(rol => rol.id === query.id)) await escribir(ruta, 'POST', [query]);
    }

    const grupos = {};
    const roles = {};
    for (const grupo of realm.groups) {
        const ruta = '/group-by-path/' + grupo.name;
        let respuesta = await solicitar(ruta, 'GET', undefined, [200, 404]);
        const nombreRol = grupo.realmRoles?.[0];
        const rol = nombreRol ? await leer('/roles/' + nombreRol) : null;
        exigir(!rol || (!rol.clientRole && !rol.composite), 'El rol de negocio debe ser directo y de realm.');
        if (respuesta.status === 404) {
            await crear('/groups', { name: grupo.name });
            respuesta = await solicitar(ruta);
            const nuevo = await respuesta.clone().json();
            if (rol) await escribir('/groups/' + nuevo.id + '/role-mappings/realm', 'POST', [rol]);
        }
        const remoto = await respuesta.json();
        const mapeos = await leer('/groups/' + remoto.id + '/role-mappings');
        exigir(remoto.path === '/' + grupo.name && !remoto.subGroupCount
            && !Object.keys(mapeos.clientMappings ?? {}).length
            && iguales((mapeos.realmMappings ?? []).map(rol => rol.id), rol ? [rol.id] : []),
        'Revisa el grupo existente ' + grupo.name + ' y sus roles.');
        grupos[grupo.name] = remoto.id;
        if (rol) roles[rol.name] = rol.id;
    }

    const permisosCliente = await buscarCliente('admin-permissions');
    const authz = '/clients/' + permisosCliente.id + '/authz/resource-server';
    async function asegurar(tipo, definicion) {
        const ruta = authz + '/' + tipo;
        const resultado = await solicitar(ruta + '/search?name=' + definicion.name, 'GET', undefined, [200, 204, 404]);
        const existente = resultado.status === 200 ? await resultado.json() : null;
        const recurso = existente ?? await (await crear(ruta, definicion)).json();
        return leer(ruta + '/' + recurso.id);
    }

    const politica = await asegurar('policy/user', { name: socio, logic: 'POSITIVE', users: [cuenta.id] });
    exigir(politica.logic === 'POSITIVE' && iguales(politica.users, [cuenta.id]),
        'Revisa la política existente ' + socio + '.');

    for (const permiso of [
        { name: 'p43-gestion', resourceType: 'Groups', resources: [grupos['usuarios-administrados']],
            scopes: ['view', 'view-members', 'manage-members', 'manage-membership', 'manage-membership-of-members'] },
        { name: 'p43-grupos-roles', resourceType: 'Groups',
            resources: [grupos['usuarios-rol-administrador'], grupos['usuarios-rol-recepcionista']],
            scopes: ['view', 'manage-membership'] },
        { name: 'p43-roles', resourceType: 'Roles', resources: Object.values(roles), scopes: ['map-role'] }
    ]) {
        const actual = await asegurar('permission/scope', {
            ...permiso, policies: [socio], decisionStrategy: 'UNANIMOUS'
        });
        const ruta = authz + '/policy/' + actual.id;
        const [recursos, operaciones, politicas] = await Promise.all([
            leer(ruta + '/resources'), leer(ruta + '/scopes'), leer(ruta + '/associatedPolicies')
        ]);
        exigir(actual.resourceType === permiso.resourceType && actual.decisionStrategy === 'UNANIMOUS'
            && iguales(recursos.map(recurso => recurso.name), permiso.resources)
            && iguales(operaciones.map(scope => scope.name), permiso.scopes)
            && iguales(politicas.map(policy => policy.id), [politica.id]),
        'Revisa el permiso existente ' + permiso.name + '.');
    }

    const perfil = await leer('/users/profile');
    const atributoAlta = perfil.attributes.find(campo => campo.name === 'p4AltaId');
    if (!atributoAlta) {
        perfil.attributes.push({
            name: 'p4AltaId', displayName: 'Correlación de alta de Usuarios', multivalued: false,
            permissions: { view: ['admin'], edit: ['admin'] },
            validations: { pattern: { pattern: '^[0-9a-f]{8}(-[0-9a-f]{4}){3}-[0-9a-f]{12}$' } }
        });
        await solicitar('/users/profile', 'PUT', perfil, [200, 204]);
    } else {
        exigir(iguales(atributoAlta.permissions?.view, ['admin']) && iguales(atributoAlta.permissions?.edit, ['admin'])
            && !atributoAlta.multivalued && !atributoAlta.required,
        'Revisa los permisos del atributo de perfil p4AltaId.');
    }

    console.log('Cuenta técnica, grupos, permisos FGAP y perfil de alta de Usuarios verificados.');
}

function prepararGmail(local) {
    const user = local.KEYCLOAK_SMTP_GMAIL_USER?.trim();
    const password = local.KEYCLOAK_SMTP_GMAIL_APP_PASSWORD?.replace(/ /g, '');
    const from = local.KEYCLOAK_SMTP_GMAIL_FROM?.trim() || user;
    const direccionValida = /^[^\s<>,;@]+@[^\s<>,;@]+\.[^\s<>,;@]+$/;
    exigir(user && direccionValida.test(user), 'Completa KEYCLOAK_SMTP_GMAIL_USER con la cuenta autenticada.');
    exigir(password && /^[A-Za-z0-9]{16}$/.test(password),
        'Completa KEYCLOAK_SMTP_GMAIL_APP_PASSWORD con una contraseña de aplicación de Google.');
    exigir(direccionValida.test(from), 'KEYCLOAK_SMTP_GMAIL_FROM debe ser una dirección individual de alias verificado.');
    return { ...gmail, user, password, from };
}

function identificarSmtp(activo = {}) {
    if (Object.entries(realm.smtpServer).every(([campo, valor]) => activo[campo] === valor)
        && !activo.password && !activo.user && !activo.authTokenClientSecret) return 'mailpit';
    if (Object.entries(gmail).every(([campo, valor]) => activo[campo] === valor)
        && activo.user && activo.password && activo.from) return 'gmail';
    return 'otra configuración';
}

configurar().catch(error => {
    console.error(error instanceof ErrorConfiguracion ? error.message : 'Falló la comunicación o configuración de Keycloak.');
    process.exitCode = 1;
});
