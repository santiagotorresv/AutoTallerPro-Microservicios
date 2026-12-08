// Prepara y levanta el entorno local completo en un solo paso. Se puede repetir:
// conserva .env, volúmenes y datos, y solo completa lo que falta.
// Crea la estructura de cada base y, si no existe, el primer administrador de
// Usuarios por invitación. Con --datos-demo agrega los datos de ejemplo de infra/demo.
const { existsSync, readFileSync, writeFileSync } = require('node:fs');
const { join, delimiter } = require('node:path');
const { spawnSync } = require('node:child_process');
const { randomBytes, randomUUID } = require('node:crypto');
const { parseEnv } = require('node:util');

const raiz = join(__dirname, '..');
process.chdir(raiz);
const modoNube = process.argv.includes('--nube');
if (modoNube && !process.env.COMPOSE_FILE) {
    const archivos = ['docker-compose.yml', 'docker-compose.nube.yml'];
    if (existsSync('tmp/docker-local/compose.local.yml')) archivos.push('tmp/docker-local/compose.local.yml');
    process.env.COMPOSE_FILE = archivos.join(delimiter);
}

const proyecto = process.env.COMPOSE_PROJECT_NAME || 'autotaller-ec3';
const realm = JSON.parse(readFileSync(join(__dirname, 'keycloak', 'autotaller-realm.json'), 'utf8'));
const secretosClientes = {
    'autotaller-usuarios-api': 'KEYCLOAK_USUARIOS_CLIENT_SECRET',
    'autotaller-frontend': 'KEYCLOAK_FRONTEND_CLIENT_SECRET'
};

const clienteMysql = 'MYSQL_PWD="$MYSQL_PASSWORD" exec mysql --default-character-set=utf8mb4 --protocol=TCP '
    + '--host=127.0.0.1 --user="$MYSQL_USER" --database="$MYSQL_DATABASE"';
const clientePostgres = 'PGPASSWORD="$POSTGRES_PASSWORD" exec psql -v ON_ERROR_STOP=1 -q -h 127.0.0.1 -U "$POSTGRES_USER" -d "$POSTGRES_DB"';
const clienteMongo = 'archivo=/tmp/esquema-$$.js; cat > "$archivo"; mongosh --quiet --norc --host 127.0.0.1 '
    + '--username "$MONGO_APP_USERNAME" --password "$MONGO_APP_PASSWORD" '
    + '--authenticationDatabase "$MONGO_INITDB_DATABASE" "$MONGO_INITDB_DATABASE" "$archivo"; rm -f "$archivo"';
// Los esquemas cambian validadores (collMod), que el usuario de la aplicación no puede ejecutar.
const esquemaMongo = 'archivo=/tmp/esquema-$$.js; cat > "$archivo"; mongosh --quiet --norc --host 127.0.0.1 '
    + '--username "$MONGO_INITDB_ROOT_USERNAME" --password "$MONGO_INITDB_ROOT_PASSWORD" '
    + '--authenticationDatabase admin "$MONGO_INITDB_DATABASE" "$archivo"; rm -f "$archivo"';

const esquemas = [
    { modulo: 'Usuarios', servicio: 'mysql-usuarios', cliente: clienteMysql,
        archivos: ['infra/mysql/usuarios/001_persistencia_usuarios.sql',
            'infra/mysql/usuarios/002_altas_usuarios.sql',
            'infra/mysql/usuarios/003_administracion_usuarios.sql',
            'infra/mysql/usuarios/004_auditoria_operaciones.sql'] },
    { modulo: 'Clientes/Vehículos', servicio: 'postgres-clientes', cliente: clientePostgres,
        archivos: ['microservices/clientes-vehiculos/AutoTallerPro.ClientesVehiculos.Infrastructure/Esquema/001_clientes_vehiculos.sql',
            'microservices/clientes-vehiculos/AutoTallerPro.ClientesVehiculos.Infrastructure/Esquema/002_placa_extranjera.sql',
            'microservices/clientes-vehiculos/AutoTallerPro.ClientesVehiculos.Infrastructure/Esquema/003_auditoria_clientes_vehiculos.sql',
            'microservices/clientes-vehiculos/AutoTallerPro.ClientesVehiculos.Infrastructure/Esquema/004_identidad_auditoria.sql',
            'microservices/clientes-vehiculos/AutoTallerPro.ClientesVehiculos.Infrastructure/Esquema/005_interfaz_clientes_vehiculos.sql',
            'microservices/clientes-vehiculos/AutoTallerPro.ClientesVehiculos.Infrastructure/Esquema/006_validaciones_saga.sql',
            'microservices/clientes-vehiculos/AutoTallerPro.ClientesVehiculos.Infrastructure/Esquema/007_auditoria_operaciones.sql'] },
    { modulo: 'Servicios', servicio: 'mysql-servicios', cliente: clienteMysql,
        archivos: ['microservices/servicios/AutoTallerPro.Servicios.Infrastructure/Esquema/001_catalogo_servicios.sql',
            'microservices/servicios/AutoTallerPro.Servicios.Infrastructure/Esquema/002_auditoria_catalogo_servicios.sql',
            'microservices/servicios/AutoTallerPro.Servicios.Infrastructure/Esquema/003_identidad_auditoria_servicios.sql',
            'microservices/servicios/AutoTallerPro.Servicios.Infrastructure/Esquema/004_reservas_servicios.sql',
            'microservices/servicios/AutoTallerPro.Servicios.Infrastructure/Esquema/005_auditoria_operaciones.sql'] },
    { modulo: 'Mecánicos', servicio: 'mongo-mecanicos', cliente: esquemaMongo,
        archivos: ['microservices/mecanicos/AutoTallerPro.Mecanicos.Infrastructure/Esquema/001_mecanicos.js',
            'microservices/mecanicos/AutoTallerPro.Mecanicos.Infrastructure/Esquema/002_asignaciones_mecanico.js',
            'microservices/mecanicos/AutoTallerPro.Mecanicos.Infrastructure/Esquema/003_auditoria_operaciones.js',
            'microservices/mecanicos/AutoTallerPro.Mecanicos.Infrastructure/Esquema/004_interfaz_mecanicos.js'] },
    { modulo: 'Órdenes', servicio: 'postgres-ordenes', cliente: clientePostgres,
        archivos: ['microservices/ordenes/AutoTallerPro.Ordenes.Infrastructure/Esquema/001_ordenes.sql',
            'microservices/ordenes/AutoTallerPro.Ordenes.Infrastructure/Esquema/002_validacion_referencia.sql',
            'microservices/ordenes/AutoTallerPro.Ordenes.Infrastructure/Esquema/003_auditoria_operaciones.sql',
            'microservices/ordenes/AutoTallerPro.Ordenes.Infrastructure/Esquema/004_referencias_separadas.sql'] },
    { modulo: 'Reportes', servicio: 'mysql-reportes', cliente: clienteMysql,
        archivos: ['infra/mysql/reportes/001_reportes.sql',
            'infra/mysql/reportes/002_recuperacion_inbox.sql',
            'infra/mysql/reportes/003_auditoria_operaciones.sql'] }
];

// Cupos de la saga: 10 por servicio. INSERT IGNORE no toca los saldos ya existentes.
const capacidadInicial = 'INSERT IGNORE INTO capacidad_servicio (servicio_id, capacidad, disponible) '
    + 'SELECT id, 10, 10 FROM servicios;';

const datosDemo = [
    { modulo: 'Clientes/Vehículos', servicio: 'postgres-clientes', cliente: clientePostgres, archivo: 'infra/demo/clientes_vehiculos.sql' },
    { modulo: 'Servicios', servicio: 'mysql-servicios', cliente: clienteMysql, archivo: 'infra/demo/servicios.sql' },
    { modulo: 'Mecánicos', servicio: 'mongo-mecanicos', cliente: clienteMongo, archivo: 'infra/demo/mecanicos.js' }
];

class ErrorEntorno extends Error {}

function exigir(condicion, mensaje) {
    if (!condicion) throw new ErrorEntorno(mensaje);
}

function paso(texto) {
    console.log('\n== ' + texto);
}

function ejecutar(comando, argumentos, { entrada, capturar = false, permitirFallo = false } = {}) {
    const resultado = spawnSync(comando, argumentos, {
        input: entrada,
        stdio: [entrada === undefined ? 'inherit' : 'pipe', capturar ? 'pipe' : 'inherit', capturar ? 'pipe' : 'inherit'],
        encoding: capturar ? 'utf8' : undefined
    });
    exigir(!resultado.error, 'No se pudo ejecutar ' + comando + '. ¿Está instalado y en el PATH?');
    const detalle = capturar ? (resultado.stderr || '').trim().split(/\r?\n/).slice(-3).join('\n') : '';
    exigir(permitirFallo || resultado.status === 0, 'Falló: ' + comando + ' ' + argumentos.slice(0, 4).join(' ')
        + (detalle ? '\n' + detalle : ''));
    return resultado;
}

const compose = (argumentos, opciones) => ejecutar('docker', ['compose', ...argumentos], opciones);
const enContenedor = (servicio, script, opciones) =>
    compose(['exec', '-T', servicio, 'sh', '-ec', script], opciones);

function leerArgumentos() {
    const opciones = { admin: 'administrador@autotaller.test', nombre: 'Administrador', apellido: 'Principal', clave: null, demo: false };
    const nombres = { '--admin': 'admin', '--nombre': 'nombre', '--apellido': 'apellido', '--clave': 'clave' };
    const argumentos = process.argv.slice(2);
    for (let i = 0; i < argumentos.length; i++) {
        if (argumentos[i] === '--nube') continue;
        if (argumentos[i] === '--datos-demo') {
            opciones.demo = true;
            continue;
        }
        const campo = nombres[argumentos[i]];
        exigir(campo && argumentos[i + 1], 'Uso: node infra/levantar-entorno.cjs [--nube] [--datos-demo] [--admin correo] '
            + '[--nombre N] [--apellido A] [--clave uuid]');
        opciones[campo] = argumentos[++i];
    }
    return opciones;
}

function prepararEnv() {
    const plantilla = readFileSync('.env.example', 'utf8');
    if (!existsSync('.env')) {
        const volumenes = ejecutar('docker', ['volume', 'ls', '-q', '--filter', 'label=com.docker.compose.project=' + proyecto],
            { capturar: true }).stdout.trim();
        exigir(!volumenes, 'Hay volúmenes de ' + proyecto + ' pero falta .env. Recupera tu .env anterior: '
            + 'las contraseñas nuevas no coincidirían con las bases existentes.');
        writeFileSync('.env', plantilla);
        console.log('Se creó .env desde .env.example.');
    }

    const texto = readFileSync('.env', 'utf8');
    const salto = texto.includes('\r\n') ? '\r\n' : '\n';
    const lineas = texto.split(/\r?\n/);
    const presentes = new Set(lineas.map(linea => linea.split('=')[0]));
    for (const linea of plantilla.split(/\r?\n/)) {
        const nombre = linea.split('=')[0];
        if (/^[A-Z0-9_]+=/.test(linea) && !presentes.has(nombre)) lineas.push(linea);
    }

    let generadas = 0;
    const resultado = lineas.map(linea => {
        const [nombre, ...resto] = linea.split('=');
        const vacia = /^[A-Z0-9_]+_PASSWORD$/.test(nombre) && resto.join('=').trim() === '';
        if (!vacia || nombre === 'KEYCLOAK_SMTP_GMAIL_APP_PASSWORD') return linea;
        generadas++;
        return nombre + '=' + randomBytes(18).toString('base64url');
    });
    writeFileSync('.env', resultado.join(salto));
    console.log(generadas ? 'Contraseñas locales generadas: ' + generadas + '.' : 'El .env ya tenía sus contraseñas.');
}

function leerEnv() {
    return { ...parseEnv(readFileSync('.env', 'utf8')), ...process.env };
}

function guardarEnv(nombre, valor) {
    const texto = readFileSync('.env', 'utf8');
    const linea = new RegExp('^' + nombre + '=.*$', 'm');
    writeFileSync('.env', linea.test(texto) ? texto.replace(linea, () => nombre + '=' + valor)
        : texto.replace(/\s*$/, '') + '\n' + nombre + '=' + valor + '\n');
}

async function keycloak(env) {
    const base = 'http://127.0.0.1:' + (env.KEYCLOAK_PORT || 8180);
    const respuesta = await fetch(base + '/realms/master/protocol/openid-connect/token', {
        method: 'POST',
        signal: AbortSignal.timeout(20000),
        body: new URLSearchParams({
            grant_type: 'password', client_id: 'admin-cli',
            username: env.KEYCLOAK_BOOTSTRAP_ADMIN_USERNAME, password: env.KEYCLOAK_BOOTSTRAP_ADMIN_PASSWORD
        })
    });
    exigir(respuesta.status === 200, 'Keycloak rechazó la cuenta administrativa de .env (HTTP ' + respuesta.status + ').');
    const { access_token: token } = await respuesta.json();
    return (ruta, metodo = 'GET', datos) => fetch(base + '/admin/realms' + ruta, {
        method: metodo,
        signal: AbortSignal.timeout(30000),
        headers: { Authorization: 'Bearer ' + token, 'Content-Type': 'application/json' },
        ...(datos === undefined ? {} : { body: datos })
    });
}

async function prepararRealm() {
    const solicitar = await keycloak(leerEnv());
    const existente = await solicitar('/' + realm.realm);
    if (existente.status === 404) {
        const creado = await solicitar('', 'POST', readFileSync(join(__dirname, 'keycloak', 'autotaller-realm.json')));
        exigir(creado.status === 201, 'No se pudo importar el realm (HTTP ' + creado.status + ').');
        console.log('Realm ' + realm.realm + ' importado.');
    } else {
        exigir(existente.status === 200, 'No se pudo consultar el realm (HTTP ' + existente.status + ').');
        console.log('El realm ' + realm.realm + ' ya existe; se conserva.');
    }
}

async function guardarSecretos() {
    const solicitar = await keycloak(leerEnv());
    let cambios = 0;
    for (const [clientId, variable] of Object.entries(secretosClientes)) {
        const [cliente] = await (await solicitar('/' + realm.realm + '/clients?clientId=' + clientId)).json();
        exigir(cliente, 'No existe el cliente ' + clientId + ' en el realm.');
        const { value } = await (await solicitar('/' + realm.realm + '/clients/' + cliente.id + '/client-secret')).json();
        exigir(value, 'Keycloak no devolvió el secreto de ' + clientId + '.');
        if (leerEnv()[variable] !== value) {
            guardarEnv(variable, value);
            cambios++;
        }
    }
    console.log(cambios ? 'Secretos de Keycloak guardados en .env: ' + cambios + '.' : 'Los secretos de .env ya coinciden con Keycloak.');
}

function usaBaseLocal(servicio) {
    return !modoNube || !['postgres-clientes', 'mongo-mecanicos'].includes(servicio);
}

function aplicarEsquemas() {
    for (const { modulo, servicio, cliente, archivos } of esquemas) {
        if (!usaBaseLocal(servicio)) {
            console.log(modulo + ': base en la nube; se conserva el esquema preparado previamente.');
            continue;
        }
        for (const archivo of archivos) {
            enContenedor(servicio, cliente, { entrada: readFileSync(archivo), capturar: true });
        }
        console.log(modulo + ': estructura lista (' + archivos.length + ' script' + (archivos.length > 1 ? 's' : '') + ').');
    }
}

function aplicarDatosDemo() {
    for (const { modulo, servicio, cliente, archivo } of datosDemo) {
        if (!usaBaseLocal(servicio)) continue;
        enContenedor(servicio, cliente, { entrada: readFileSync(archivo), capturar: true });
        console.log(modulo + ': datos de ejemplo listos (' + archivo + ').');
    }
}

function primerAdministrador(opciones) {
    const consulta = enContenedor('mysql-usuarios', clienteMysql + ' -N -e "SELECT COUNT(*) FROM FichasAdministrativas"',
        { capturar: true });
    if (Number(consulta.stdout.trim()) > 0) {
        console.log('Usuarios ya tiene cuentas; no se crea otro administrador.');
        return;
    }

    const clave = opciones.clave ?? randomUUID();
    const datos = JSON.stringify({ clave, email: opciones.admin, nombre: opciones.nombre, apellido: opciones.apellido });
    const resultado = compose(['exec', '-T', 'ms-usuarios', 'dotnet', 'AutoTallerPro.Usuarios.Api.dll',
        '--aprovisionar-primer-administrador'], { entrada: datos, capturar: true, permitirFallo: true });
    if (resultado.status !== 0) {
        console.error(resultado.stderr.trim());
        throw new ErrorEntorno('No se completó el primer administrador. Repite con la misma clave: '
            + 'node infra/levantar-entorno.cjs --admin ' + opciones.admin + ' --clave ' + clave);
    }
    const creado = JSON.parse(resultado.stdout.trim().split(/\r?\n/).pop());
    console.log('Primer administrador creado: ' + creado.username + ' (' + opciones.admin + ').');
    console.log('Abre la invitación en Mailpit (http://127.0.0.1:' + (leerEnv().MAILPIT_WEB_PORT || 8025)
        + '), verifica el correo y elige la contraseña.');
}

async function principal() {
    const opciones = leerArgumentos();
    const [mayor] = process.versions.node.split('.').map(Number);
    exigir(mayor >= 22, 'Se necesita Node.js 22 o posterior.');
    exigir(ejecutar('docker', ['info'], { capturar: true, permitirFallo: true }).status === 0,
        'Docker no responde. Abre Docker Desktop y espera a que diga que está en ejecución.');

    paso('1/7 Archivo .env');
    prepararEnv();
    if (modoNube) {
        const env = leerEnv();
        exigir(env.POSTGRES_CLIENTES_CONNECTION_STRING && env.MONGO_MECANICOS_CONNECTION_STRING,
            'El modo nube requiere las conexiones de Neon y Atlas en .env. Aplica antes los esquemas de Clientes/Vehículos 001–007 y de Mecánicos.');
    }

    paso('2/7 Bases de datos, RabbitMQ, Keycloak y Mailpit');
    const bases = esquemas.map(esquema => esquema.servicio).filter(usaBaseLocal);
    compose(['up', '-d', '--wait', '--wait-timeout', '300', ...bases, 'rabbitmq', 'keycloak', 'mailpit']);

    paso('3/7 Realm de Keycloak');
    await prepararRealm();

    paso('4/7 Cuenta técnica de Usuarios, tema e idioma');
    ejecutar(process.execPath, ['infra/keycloak/configurar-usuarios-admin.cjs']);
    ejecutar(process.execPath, ['infra/keycloak/configurar-usuarios-admin.cjs', '--tema']);
    await guardarSecretos();

    paso('5/7 Estructura de las bases' + (opciones.demo ? ' y datos de ejemplo' : ' (sin datos)'));
    aplicarEsquemas();
    if (opciones.demo) aplicarDatosDemo();
    enContenedor('mysql-servicios', clienteMysql, { entrada: capacidadInicial, capturar: true });
    console.log('Servicios: capacidad inicial de 10 cupos para los servicios sin cupo configurado.');

    paso('6/7 Compilación y arranque de aplicaciones con los esquemas y secretos preparados');
    compose(['up', '-d', '--build', '--wait', '--wait-timeout', '300']);
    compose(['exec', '-T', 'ms-usuarios', 'dotnet', 'AutoTallerPro.Usuarios.Api.dll', '--verificar-mysql']);
    compose(['exec', '-T', 'ms-usuarios', 'dotnet', 'AutoTallerPro.Usuarios.Api.dll', '--verificar-keycloak-admin']);

    paso('7/7 Primer administrador');
    primerAdministrador(opciones);
    ejecutar(process.execPath, ['infra/keycloak/configurar-usuarios-admin.cjs', '--smtp', 'estado']);

    const env = leerEnv();
    console.log('\nEntorno listo.');
    console.log('  Aplicación: http://127.0.0.1:5105  (usa 127.0.0.1, no localhost)');
    console.log('  Correo de prueba (Mailpit): http://127.0.0.1:' + (env.MAILPIT_WEB_PORT || 8025));
    console.log('  Consola de Keycloak: http://127.0.0.1:' + (env.KEYCLOAK_PORT || 8180) + '/admin/');
    console.log('Bases para DBeaver o Compass (host 127.0.0.1; usuario y contraseña en .env):');
    console.log(modoNube ? '  Clientes/Vehículos: Neon (conexión de .env)' : '  PostgreSQL Clientes/Vehículos: puerto ' + (env.POSTGRES_CLIENTES_PORT || 5433) + ', base ' + env.POSTGRES_CLIENTES_DB);
    console.log('  MySQL Servicios: puerto ' + (env.MYSQL_SERVICIOS_PORT || 3307) + ', base ' + env.MYSQL_SERVICIOS_DB);
    console.log('  MySQL Usuarios: puerto ' + (env.MYSQL_USUARIOS_PORT || 3308) + ', base ' + env.MYSQL_USUARIOS_DB);
    console.log(modoNube ? '  Mecánicos: MongoDB Atlas (conexión de .env)' : '  MongoDB Mecánicos: puerto ' + (env.MONGO_MECANICOS_PORT || 27018) + ', base ' + env.MONGO_MECANICOS_DB
        + ' (authSource ' + env.MONGO_MECANICOS_DB + ')');
    console.log('  PostgreSQL Órdenes: puerto ' + (env.POSTGRES_ORDENES_PORT || 5434) + ', base ' + env.POSTGRES_ORDENES_DB);
    console.log('  MySQL Reportes: puerto ' + (env.MYSQL_REPORTES_PORT || 3309) + ', base ' + env.MYSQL_REPORTES_DB);
    console.log('  Consola de RabbitMQ: http://localhost:' + (env.RABBITMQ_WEB_PORT || 15672) + ' (RABBITMQ_USER de .env)');
    console.log('Para detenerlo sin perder datos: docker compose stop');
}

principal().catch(error => {
    console.error('\n' + (error instanceof ErrorEntorno ? error.message : 'Error inesperado: ' + error.message));
    process.exitCode = 1;
});
