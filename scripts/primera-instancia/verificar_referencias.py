#!/usr/bin/env python3
"""Prueba Clientes/Vehículos Saga en PostgreSQL temporal y topología RabbitMQ aislada."""
import argparse
import json
import os
from pathlib import Path
import re
import secrets
import subprocess
import tempfile
import time
import uuid

RAIZ = Path(__file__).resolve().parents[2]
ETIQUETA = "autotaller.referencias.pruebas"


def ejecutar(args, **opciones):
    resultado = subprocess.run(args, text=True, capture_output=True, **opciones)
    if resultado.returncode:
        detalle = re.sub(r"(?i)(password|pwd|clave)=([^;\s]+)", r"\1=[oculto]", resultado.stderr[-1600:])
        raise RuntimeError(f"Falló {args[0]}: {detalle.strip()}")
    return resultado.stdout.strip()


def principal():
    argumentos = argparse.ArgumentParser(description=__doc__)
    argumentos.add_argument("--rabbit-contenedor", help="RabbitMQ del proyecto; solo se crearán colas test.referencias.UUID.")
    opciones = argumentos.parse_args()
    ejecutar(["docker", "info", "--format", "{{.ServerVersion}}"])
    total = int(ejecutar(["docker", "info", "--format", "{{.MemTotal}}"])); usados = 0
    consumos = ejecutar(["docker", "stats", "--no-stream", "--format", "{{.MemUsage}}"])
    unidades = {"B": 1, "KiB": 1024, "MiB": 1024**2, "GiB": 1024**3, "kB": 1000, "MB": 1000**2, "GB": 1000**3}
    for consumo in consumos.splitlines():
        valor = re.fullmatch(r"([0-9.]+)([A-Za-z]+)", consumo.split("/", 1)[0].strip())
        if valor is None or valor[2] not in unidades:
            raise RuntimeError("No se pudo interpretar el consumo de memoria de Docker.")
        usados += float(valor[1]) * unidades[valor[2]]
    if usados / total > 0.8:
        raise RuntimeError("Docker supera el 80% de memoria; no se inicia otra base de prueba.")

    identificador = uuid.uuid4().hex[:10]
    nombre = "autotaller-referencias-prueba-" + identificador
    base = "test_referencias_" + identificador
    ordenes = base + "_ordenes"
    clave = secrets.token_hex(24)
    entorno = os.environ.copy()
    if opciones.rabbit_contenedor:
        configuracion = json.loads(ejecutar(["docker", "inspect", "--format", "{{json .Config}}", opciones.rabbit_contenedor]))
        etiquetas = configuracion.get("Labels", {})
        if etiquetas.get("com.docker.compose.project") != "autotaller-ec3" or etiquetas.get("com.docker.compose.service") != "rabbitmq":
            raise RuntimeError("El contenedor indicado no pertenece al RabbitMQ de este proyecto.")
        variables = dict(v.split("=", 1) for v in configuracion["Env"] if "=" in v)
        puerto_rabbit = ejecutar(["docker", "port", opciones.rabbit_contenedor, "5672/tcp"]).splitlines()[0].rsplit(":", 1)[1]
        entorno.update(P1_SAGA_RABBIT="true", P1_SAGA_RABBIT_PUERTO=puerto_rabbit,
            P1_SAGA_RABBIT_USUARIO=variables["RABBITMQ_DEFAULT_USER"],
            P1_SAGA_RABBIT_CLAVE=variables["RABBITMQ_DEFAULT_PASS"])

    creado = False
    with tempfile.TemporaryDirectory(prefix="autotaller-referencias-") as temporal:
        archivo = Path(temporal) / "postgres.env"
        archivo.write_text(f"POSTGRES_DB={base}\nPOSTGRES_USER=pruebas\nPOSTGRES_PASSWORD={clave}\n")
        archivo.chmod(0o600)
        try:
            ejecutar(["docker", "run", "-d", "--name", nombre, "--label", ETIQUETA + "=" + identificador,
                "--memory", "384m", "--tmpfs", "/var/lib/postgresql/data", "--env-file", str(archivo),
                "-p", "127.0.0.1::5432", "postgres:17"])
            creado = True
            for _ in range(100):
                try:
                    ejecutar(["docker", "exec", nombre, "sh", "-ec",
                        'PGPASSWORD="$POSTGRES_PASSWORD" psql -h 127.0.0.1 -U "$POSTGRES_USER" -d "$POSTGRES_DB" -qAtc "SELECT 1"'])
                    break
                except RuntimeError:
                    time.sleep(0.5)
            else:
                raise RuntimeError("PostgreSQL temporal no respondió.")
            ejecutar(["docker", "exec", "-i", nombre, "psql", "-v", "ON_ERROR_STOP=1", "-U", "pruebas", "-d", base],
                input=f'CREATE DATABASE "{ordenes}";')
            puerto = ejecutar(["docker", "port", nombre, "5432/tcp"]).splitlines()[0].rsplit(":", 1)[1]
            cadena = f"Host=127.0.0.1;Port={puerto};Username=pruebas;Password={clave};Pooling=false;Database="
            entorno.update(P1_SAGA_POSTGRES=cadena + base, P1_SAGA_ORDENES=cadena + ordenes)
            print("PostgreSQL temporal listo. Las bases del equipo no se usarán en estas pruebas.", flush=True)
            return subprocess.run(["dotnet", "test", "tests/AutoTallerPro.GrupoUno.Tests", "--no-restore",
                "--disable-build-servers", "-m:1", "-nr:false", "--verbosity", "quiet", "--filter",
                "FullyQualifiedName~ReferenciaSagaPostgresTests|FullyQualifiedName~ReferenciaSagaRabbitTests",
                "--logger", "trx;LogFileName=referencias-saga.trx"], cwd=RAIZ, env=entorno).returncode
        finally:
            if creado:
                valor = ejecutar(["docker", "inspect", "--format", "{{json .Config.Labels}}", nombre])
                if json.loads(valor).get(ETIQUETA) == identificador:
                    ejecutar(["docker", "rm", "-f", nombre])
                    print("Retirado únicamente el PostgreSQL temporal de esta ejecución.", flush=True)


if __name__ == "__main__":
    try:
        raise SystemExit(principal())
    except (subprocess.CalledProcessError, RuntimeError, KeyError) as error:
        print("No se completó la verificación aislada:", str(error) if isinstance(error, RuntimeError) else type(error).__name__)
        raise SystemExit(1)
