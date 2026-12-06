# C4 nivel 3 · Componentes de Reportes

Diagrama de componentes del contenedor `ms-reportes`. No describe la saga ni la
topología definitiva de RabbitMQ, que pertenecen a P6.

```mermaid
flowchart LR
    subgraph Personas[Actores]
        Admin[Administrador]
        Recep[Recepcionista]
    end

    subgraph Externos[Sistemas externos]
        GW[Gateway YARP]
        KC[Keycloak]
        MQ[(RabbitMQ)]
        Ordenes[API de Órdenes · P6]
        Servicios[API de Servicios · P2]
    end

    subgraph Reportes[Contenedor ms-reportes]
        subgraph Api[Capa Api]
            EP_R1[Endpoints de comprobantes]
            EP_R23[Endpoints R2 y R3]
            Seguridad[Autenticación JWT y políticas]
            Token[Adaptador de access token]
        end

        subgraph App[Capa Application]
            Generar[GenerarComprobanteServicio]
            Consultar[ConsultarComprobanteServicio]
            Origen[OrigenReportes]
            R2[ReporteR2Servicio]
            R3[ReporteR3Servicio]
            Consulta[ConsultaOrdenes]
            Puertos[Puertos: IComprobantes, IInboxEventos, IBitacoraReportes, IGeneradorComprobante, IProcesadorConfirmacion]
        end

        subgraph Infra[Capa Infrastructure]
            Consumidor[ConsumidorConfirmacionRabbitMq]
            Pdf[GeneradorComprobanteQuestPdf]
            Comprobantes[ComprobantesMySql]
            Auditoria[AuditoriaReportesMySql]
            Inbox[InboxEventosMySql]
            Bitacora[BitacoraConsultasMySql]
            ClienteOrdenes[ClienteOrdenesHttp]
            ClienteCatalogo[ClienteCatalogoServiciosHttp]
        end

        subgraph Datos[Persistencia]
            MySQL[(MySQL reportes)]
        end
    end

    Admin -->|HTTPS| GW
    Recep -->|HTTPS| GW
    GW -->|/api/reportes/*| Seguridad
    Seguridad -->|valida token| KC
    Seguridad --> EP_R1
    Seguridad --> EP_R23

    EP_R1 --> Consultar
    EP_R23 --> R2
    EP_R23 --> R3
    Token --> ClienteOrdenes
    Token --> ClienteCatalogo

    R2 --> Origen
    R3 --> Origen
    Origen --> Consulta
    Consulta --> ClienteOrdenes
    Origen --> ClienteCatalogo
    ClienteOrdenes -->|GET /api/ordenes-trabajo| GW
    ClienteCatalogo -->|GET /api/servicios/*| GW
    GW --> Ordenes
    GW --> Servicios

    MQ -->|evt.ot.confirmada| Consumidor
    Consumidor --> Generar
    Generar --> Pdf
    Generar --> Comprobantes
    Generar --> Inbox
    Generar --> Auditoria
    Consultar --> Comprobantes
    Consultar --> Auditoria
    Consulta --> Bitacora

    Comprobantes --> MySQL
    Inbox --> MySQL
    Auditoria --> MySQL
    Bitacora --> MySQL
```

## Componentes

| Componente | Capa | Responsabilidad |
|---|---|---|
| `AutenticacionReportes` | Api | Valida el access token de Keycloak, extrae roles del realm y aplica las políticas `PersonalAutorizado` y `SoloAdministrador`. |
| `ReportesEndpoints` | Api | Expone R1, R2, R3 y sus alias; construye la correlación y traduce resultados a HTTP. |
| `TokenAccesoHttpContext` | Api | Recupera el access token de la sesión para las llamadas salientes; no lo persiste ni lo registra. |
| `GenerarComprobanteServicio` | Application | Procesa `evt.ot.confirmada`, deduplica por inbox, genera el PDF y audita el resultado. |
| `ConsultarComprobanteServicio` | Application | Devuelve `Generado`, `Pendiente` o `Inexistente` y registra la consulta. |
| `ReporteR2Servicio` / `ReporteR3Servicio` | Application | Orquestan las consultas de Órdenes y catálogo y aplican las reglas de R2/R3. |
| `OrigenReportes` | Application | Valida el período, carga cabeceras, detalles y catálogo, y detecta cambios concurrentes. |
| `ConsultaOrdenes` | Application | Agrupa cabeceras, valida contratos y audita cada lectura. |
| `ConsumidorConfirmacionRabbitMq` | Infrastructure | Consume la cola, calcula la huella y ejecuta el procesador con ACK manual. |
| `GeneradorComprobanteQuestPdf` | Infrastructure | Compone el PDF con la marca textual, datos, líneas, sumarios y paginación. |
| `ComprobantesMySql` | Infrastructure | Persiste y recupera el snapshot del comprobante. |
| `InboxEventosMySql` | Infrastructure | Deduplica por `messageId` y huella y permite reclamar mensajes abandonados. |
| `AuditoriaReportesMySql` / `BitacoraConsultasMySql` | Infrastructure | Escriben la bitácora durable en `auditoria_reporte`. |
| `ClienteOrdenesHttp` / `ClienteCatalogoServiciosHttp` | Infrastructure | Consumen Órdenes y Servicios por Gateway con Bearer, correlación, timeout y sin redirecciones. El primero vive en Reportes; el segundo en `integraciones/consultas-ordenes`. |
| MySQL `reportes` | Datos | Guarda comprobantes, auditoría e inbox. Es exclusivo de Reportes. |

## Vista dinámica R1

```mermaid
sequenceDiagram
    participant O as Órdenes (P6)
    participant MQ as RabbitMQ
    participant C as Consumidor
    participant G as GenerarComprobanteServicio
    participant I as InboxEventosMySql
    participant P as QuestPDF
    participant D as MySQL
    O->>MQ: publica evt.ot.confirmada
    MQ->>C: entrega
    C->>C: calcula SHA-256
    C->>G: ProcesarAsync(evento)
    G->>I: RegistrarAsync(messageId, huella)
    alt mensaje nuevo
        G->>D: comprobante Pendiente
        G->>P: Generar(datos)
        P-->>G: PDF
        G->>D: comprobante Generado + PDF
        G->>I: MarcarProcesado
        G->>D: auditoría Exitoso
        C->>MQ: ACK
    else duplicado
        G->>D: auditoría duplicado
        C->>MQ: ACK
    else fallo técnico
        G->>D: comprobante Fallido + inbox Fallido
        G->>D: auditoría fallido
        C->>MQ: NACK con requeue
    end
```

## Vista dinámica R2/R3

```mermaid
sequenceDiagram
    participant U as Administrador
    participant G as Gateway
    participant A as API Reportes
    participant R as ReporteR2/R3
    participant O as API Órdenes
    participant S as API Servicios
    participant D as MySQL
    U->>G: GET /api/reportes/ordenes o /resumen-servicios
    G->>A: reenvía con JWT y correlación
    A->>A: valida rol Administrador
    A->>R: GenerarAsync(contexto, filtro)
    R->>O: lista y detalles
    R->>S: catálogo de servicios y categorías
    R->>D: auditoría de la consulta
    R-->>A: filas R2 o resumen R3
    A-->>U: 200 JSON
```

## Límites del diagrama

- `ReporteR2Servicio`, `ReporteR3Servicio`, `OrigenReportes` y `ConsultaOrdenes`
  provienen de la biblioteca compartida `integraciones/consultas-ordenes`; se
  muestran dentro del contenedor porque Reportes los compone y ejecuta.
- La API de Órdenes y el exchange/cola son responsabilidad de P6; aquí se
  representan como dependencias externas.
- La UI Razor, el gráfico y la vista previa del PDF pertenecen a P5.
- La bitácora se consulta por SQL; no hay endpoint público.
- No se representan participantes de la saga, compensaciones ni el orquestador.
