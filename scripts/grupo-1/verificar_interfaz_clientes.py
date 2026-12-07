"""Verifica la migración y la persistencia en PostgreSQL temporal; no lee .env."""
from pathlib import Path
import json
import os
import secrets
import subprocess
import tempfile
import time
import uuid

raiz = Path(__file__).resolve().parents[2]
identificador = uuid.uuid4().hex[:12]
nombre = "autotaller-interfaz-prueba-" + identificador
base = "test_interfaz_" + identificador
etiqueta = "autotaller.interfaz.pruebas"
clave = secrets.token_urlsafe(24)

def ejecutar(*args, **opciones):
    return subprocess.run(args, check=True, text=True, **opciones)

with tempfile.TemporaryDirectory(prefix="autotaller-interfaz-") as temporal:
    variables = Path(temporal) / "postgres.env"
    variables.write_text(f"POSTGRES_DB={base}\nPOSTGRES_USER=pruebas\nPOSTGRES_PASSWORD={clave}\n")
    variables.chmod(0o600)
    creado = False
    try:
        ejecutar("docker", "run", "-d", "--name", nombre, "--label", etiqueta + "=true",
                 "--memory", "384m", "--tmpfs", "/var/lib/postgresql/data:rw",
                 "--env-file", str(variables), "-p", "127.0.0.1::5432", "postgres:17", stdout=subprocess.DEVNULL)
        creado = True
        for intento in range(60):
            listo = subprocess.run(["docker", "exec", nombre, "pg_isready", "-U", "pruebas", "-d", base], stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL)
            if listo.returncode == 0:
                break
            time.sleep(0.5)
        else:
            raise RuntimeError("PostgreSQL temporal no respondió.")
        puertos = json.loads(ejecutar("docker", "inspect", "--format", "{{json .NetworkSettings.Ports}}", nombre, capture_output=True).stdout)
        puerto = puertos["5432/tcp"][0]["HostPort"]
        entorno = os.environ.copy()
        entorno["P1_INTERFAZ_POSTGRES"] = f"Host=127.0.0.1;Port={puerto};Database={base};Username=pruebas;Password={clave};Pooling=false"
        ejecutar("dotnet", "test", "tests/AutoTallerPro.GrupoUno.Tests/AutoTallerPro.GrupoUno.Tests.csproj",
                 "--no-restore", "--disable-build-servers", "-m:1", "-nr:false",
                 "--filter", "FullyQualifiedName~InterfazPostgresTests", cwd=raiz, env=entorno)
    finally:
        if creado:
            valor = ejecutar("docker", "inspect", "--format", '{{index .Config.Labels "' + etiqueta + '"}}', nombre, capture_output=True).stdout.strip()
            if valor == "true":
                ejecutar("docker", "rm", "-f", nombre, stdout=subprocess.DEVNULL)
                print("PostgreSQL temporal eliminado; bases del equipo intactas.")
