#!/usr/bin/env python3
"""Pruebas reales en dos bases temporales locales. No lee .env, no toca tablas de negocio."""
from pathlib import Path
import json
import os
import secrets
import subprocess
import sys
import uuid

RAIZ=Path(__file__).resolve().parents[2]
MYSQL='autotaller-ec3-mysql-reportes-1'
POSTGRES='autotaller-ec3-postgres-ordenes-1'

def ejecutar(args, **kw):
    return subprocess.run(args,check=True,text=True,capture_output=True,**kw).stdout.strip()

def inspeccionar(nombre, servicio):
    d=json.loads(ejecutar(['docker','inspect',nombre]))[0]
    if d['Config']['Labels'].get('com.docker.compose.project')!='autotaller-ec3' or d['Config']['Labels'].get('com.docker.compose.service')!=servicio:
        raise RuntimeError('El contenedor no pertenece al proyecto y servicio previstos.')
    return dict(x.split('=',1) for x in d['Config']['Env'] if '=' in x)

def mysql(sql):
    return ejecutar(['docker','exec','-i',MYSQL,'sh','-ec',
        'MYSQL_PWD="$MYSQL_ROOT_PASSWORD" mysql -uroot --batch --skip-column-names'],input=sql)

def pg(sql):
    return ejecutar(['docker','exec','-i',POSTGRES,'sh','-ec',
        'PGPASSWORD="$POSTGRES_PASSWORD" psql -h127.0.0.1 -U "$POSTGRES_USER" -d "$POSTGRES_DB" -qAt -v ON_ERROR_STOP=1'],input=sql)

def main():
    inspeccionar(MYSQL,'mysql-reportes'); p=inspeccionar(POSTGRES,'postgres-ordenes')
    nombre='test_rubrica_'+uuid.uuid4().hex[:16];clave=secrets.token_hex(24)
    mysql_creado=False;usuario_creado=False;pg_creado=False
    try:
        mysql(f"CREATE DATABASE `{nombre}`;")
        mysql_creado=True
        mysql(f"CREATE USER '{nombre}'@'%' IDENTIFIED BY '{clave}'; GRANT ALL ON `{nombre}`.* TO '{nombre}'@'%';")
        usuario_creado=True
        pg(f'CREATE DATABASE "{nombre}";');pg_creado=True
        pm=ejecutar(['docker','port',MYSQL,'3306']).splitlines()[0].rsplit(':',1)[1]
        pp=ejecutar(['docker','port',POSTGRES,'5432']).splitlines()[0].rsplit(':',1)[1]
        env={**os.environ,'RUBRICA_MYSQL':f'Server=127.0.0.1;Port={pm};Database={nombre};User ID={nombre};Password={clave}',
             'RUBRICA_POSTGRES':f'Host=127.0.0.1;Port={pp};Database={nombre};Username={p["POSTGRES_USER"]};Password={p["POSTGRES_PASSWORD"]}',
             'DOTNET_CLI_HOME':'/tmp/autotaller-dotnet','NUGET_PACKAGES':'/tmp/autotaller-nuget'}
        print('Bases temporales creadas; se comprueban recuperación, exclusión e inmutabilidad del PDF y auditoría SQL.',flush=True)
        return subprocess.run(['dotnet','test','tests/AutoTallerPro.GrupoUno.Tests','--no-restore','--disable-build-servers','-m:1','-nr:false',
            '--filter','FullyQualifiedName~RubricaPersistenciaTests|FullyQualifiedName~AuditoriaOperacionesTests|FullyQualifiedName~ReportesP4Tests',
            '--logger','trx;LogFileName=rubrica-persistencia.trx','--verbosity','quiet'],cwd=RAIZ,env=env).returncode
    finally:
        # Los únicos identificadores de borrado se generan aquí y nunca provienen de argumentos ni de .env.
        if pg_creado: pg(f'DROP DATABASE "{nombre}" WITH (FORCE);')
        if mysql_creado: mysql(f"DROP DATABASE `{nombre}`;")
        if usuario_creado: mysql(f"DROP USER '{nombre}'@'%';")
        print('Retiradas las bases temporales de esta ejecución; los contenedores y datos existentes se conservan.',flush=True)

if __name__=='__main__':
    try: sys.exit(main())
    except Exception as error:
        print('Verificación aislada incompleta: '+type(error).__name__,file=sys.stderr);sys.exit(1)
