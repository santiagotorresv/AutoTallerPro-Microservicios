#!/usr/bin/env python3
"""Verifica P2 únicamente en un MySQL efímero etiquetado; no lee .env ni monta volúmenes."""
from pathlib import Path
import json
import os
import secrets
import subprocess
import sys
import time
import uuid

RAIZ = Path(__file__).resolve().parents[2]
ETIQUETA = 'autotaller.p2.sagas.pruebas'

def ejecutar(args, **opciones):
    return subprocess.run(args, check=True, text=True, capture_output=True, **opciones).stdout.strip()

def principal():
    ejecutar(['docker', 'info', '--format', '{{.ServerVersion}}'])
    sufijo = uuid.uuid4().hex[:10]
    nombre = 'autotaller-test-p2-sagas-' + sufijo
    base = 'test_p2_sagas_' + sufijo
    clave = secrets.token_hex(24)
    creado = False
    try:
        entorno_mysql = {**os.environ, 'MYSQL_DATABASE': base, 'MYSQL_USER': 'prueba', 'MYSQL_PASSWORD': clave, 'MYSQL_ROOT_PASSWORD': clave}
        ejecutar(['docker', 'run', '-d', '--name', nombre, '--label', ETIQUETA + '=' + sufijo,
                  '--tmpfs', '/var/lib/mysql', '--memory', '768m', '-p', '127.0.0.1::3306',
                  '-e', 'MYSQL_DATABASE', '-e', 'MYSQL_USER', '-e', 'MYSQL_PASSWORD', '-e', 'MYSQL_ROOT_PASSWORD', 'mysql:8.4'], env=entorno_mysql)
        creado = True
        limite = time.monotonic() + 180
        while True:
            try:
                ejecutar(['docker', 'exec', nombre, 'sh', '-c', 'MYSQL_PWD="$MYSQL_PASSWORD" mysql --protocol=TCP -h127.0.0.1 -uprueba -Nse "SELECT 1"'])
                break
            except subprocess.CalledProcessError:
                if time.monotonic() >= limite:
                    raise RuntimeError('El MySQL temporal no inició a tiempo.')
                time.sleep(2)
        puerto = ejecutar(['docker', 'port', nombre, '3306']).rsplit(':', 1)[1]
        entorno = {**os.environ, 'P2_MYSQL_PRUEBAS': f'Server=127.0.0.1;Port={puerto};Database={base};User ID=prueba;Password={clave}', 'DOTNET_CLI_TELEMETRY_OPTOUT': '1'}
        print('MySQL temporal listo. Aplicación del esquema propuesto exclusivamente dentro de las pruebas.', flush=True)
        return subprocess.run(['dotnet', 'test', 'tests/AutoTallerPro.GrupoUno.Tests', '--no-restore', '--disable-build-servers', '-m:1', '-nr:false',
                               '--logger', 'trx;LogFileName=sagas-p1p2-mysql.trx', '--verbosity', 'quiet'], cwd=RAIZ, env=entorno).returncode
    finally:
        if creado:
            etiquetas = json.loads(ejecutar(['docker', 'inspect', '--format', '{{json .Config.Labels}}', nombre]))
            if etiquetas.get(ETIQUETA) == sufijo:
                ejecutar(['docker', 'rm', '-f', nombre])
                print('Retirado únicamente el contenedor MySQL de esta ejecución.', flush=True)

if __name__ == '__main__':
    try:
        sys.exit(principal())
    except (subprocess.CalledProcessError, RuntimeError) as error:
        print('No se pudo completar la verificación aislada de P2:', type(error).__name__, file=sys.stderr)
        sys.exit(1)
