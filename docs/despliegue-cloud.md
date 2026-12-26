# Despliegue en cloud (SaaS multi-tenant)

Core Evolution puede desplegarse como **SaaS multi-tenant**: una sola instalación central que da servicio
a muchas empresas (tenants), en vez de un PostgreSQL por cliente. La base lo soporta: app sin estado
(JWT), PostgreSQL, y aislamiento por empresa con **dos barreras** (filtro global de EF Core + RLS de
PostgreSQL). Esta guía recoge lo necesario para hacerlo bien.

## 1. Aislamiento entre empresas (lo más crítico)

El aislamiento se apoya en la RLS de PostgreSQL (políticas por `empresa_id`/`grupo_id` en cada tabla de
negocio) y en el filtro de EF Core. **La RLS solo actúa si la app se conecta con un rol restringido**,
sin superusuario y sin `BYPASSRLS`:

- Ejecuta las **migraciones** con el rol propietario (DDL).
- La **app** se conecta con el rol `alxor_app` (solo DML): ver `scripts/sql/rol-aplicacion.sql`.
- Si la conexión fuera de un superusuario (`postgres`, como en una instalación en un equipo), la aplicación crea
  `alxor_app` al arrancar y trabaja con él. En cloud no hay que depender de eso: el proceso no debe tener la
  contraseña de un superusuario.
- Vuelve a ejecutar `rol-aplicacion.sql` si una versión añade un esquema nuevo o después de restaurar una copia.

El interceptor fija en cada conexión la empresa, el grupo y el usuario de la petición, que son los que usan las
políticas. Las tablas que se consultan **antes** de elegir empresa (`empresa`, `membresia`, `rol_personalizado`)
también llevan RLS: cada usuario lee solo sus accesos y sus empresas. Detalle en `docs/seguridad.md`.

Decisión de modelo: **BD compartida (pooled)** con RLS es lo recomendado para empresas medianas
(rentable y ya soportado). BD por cliente aísla más pero multiplica coste y operación.

## 2. Base de datos

- **PostgreSQL gestionado** (Azure Database for PostgreSQL, AWS RDS/Aurora, Cloud SQL, Supabase, Neon…).
- Activa **backups automáticos y PITR** del proveedor. La copia manual del módulo Sistema sigue siendo
  útil para descargas puntuales; en cloud debe apuntar a **almacenamiento de objetos**, no a disco local.
- **Región UE** por los datos fiscales (VeriFactu/SII/AEAT) y RGPD.

- **Claves de cifrado de los certificados** (`Seguridad:CarpetaClaves`): en un volumen persistente **común a todas las instancias** y con su propia copia de
  seguridad, separada de la de la base de datos. Sin ella hay que volver a cargar el certificado de cada empresa. Ver `modulos/verifactu.md`.
- **Salida HTTPS** hacia los servidores de la AEAT (lista en `modulos/verifactu.md`).

## 3. Migraciones

En **desarrollo** la app aplica las migraciones al arrancar (comodidad). En **producción no**: con
varias instancias arrancando a la vez colisionarían, y además la app se conecta con el rol restringido
`alxor_app` (sin permisos de DDL). Por eso las migraciones se ejecutan como **paso previo controlado**
del despliegue, una sola vez y con el **rol propietario**, usando la misma imagen de la aplicación:

```bash
# Job de migración (antes de arrancar/renovar las instancias de la app).
# La cadena de conexión debe usar el rol PROPIETARIO (DDL), no alxor_app.
ConnectionStrings__AlxorCore="Host=...;Database=...;Username=<propietario>;Password=..." \
  dotnet AlxorCore.Api.dll --migrar
```

`--migrar` aplica las migraciones pendientes de todos los módulos y termina con código 0 **sin levantar
el servidor web**. Encájalo como job/initContainer (Kubernetes), release phase o paso de pipeline previo
al despliegue. La lista de contextos está centralizada en `src/AlxorCore.Api/Comun/MigradorBaseDatos.cs`
(mismo migrador que usan el arranque en desarrollo y las pruebas de integración).

## 4. Procesos en segundo plano al escalar

Los procesos periódicos (webhooks, facturación recurrente, remisión a la AEAT, buzón de correo, copias) son `HostedService`
que correrían en **cada** instancia. Con escalado horizontal eso duplicaría el trabajo (doble
facturación, doble copia). Se garantiza **un único ejecutor** con un cerrojo distribuido sobre la propia
base de datos (`pg_try_advisory_lock`, ver `src/AlxorCore.Api/Comun/CerrojoTareas.cs`): en cada ciclo
solo la instancia que obtiene el cerrojo hace el trabajo; las demás lo saltan. No necesita Redis ni un
worker aparte. En instancia única (desarrollo) el cerrojo siempre se obtiene y el comportamiento no
cambia.

Si una ejecución falla (la base de datos no responde, por ejemplo), se anota en el registro y se repite en la
siguiente (`CerrojoTareas.RepetirAsync`): un corte breve no detiene el proceso ni el programa.

## 5. Estado fuera del proceso

- **Ficheros** (PDF, logos, adjuntos) y **copias**: almacenamiento de objetos (S3/Blob/GCS), no disco local.
- **Rate-limit / caché**: si hay varias instancias, a un almacén compartido (p. ej. Redis); en memoria no
  sirve entre instancias.

## 6. Operación

- **Secretos** (cadena de conexión, clave JWT, credenciales de correo) en un gestor de secretos, no en
  `appsettings`.
- **Correo** transaccional con un proveedor (SendGrid/SES/Postmark) en vez de SMTP propio.
- **Dominio + TLS** gestionados (ingress/managed cert).
- **Observabilidad**: logs centralizados, métricas, endpoint de salud y **alertas**.
- **Alta self-service** de empresas (onboarding) y encaje de planes/instalaciones como suscripción.

## Artefactos de despliegue

La carpeta [`deploy/`](../deploy/) materializa esta estrategia en ficheros ejecutables (ver
[`deploy/README.md`](../deploy/README.md)):

- **Imagen** ([`Dockerfile`](../Dockerfile)): multi-etapa, ejecución **no-root** (`USER $APP_UID`),
  `HEALTHCHECK` sobre `/salud/vivo` y fuentes para los PDF.
- **Docker Compose de producción** (`deploy/docker-compose.prod.yml`): postgres + job `migrate` (rol
  propietario) + API (rol restringido `alxor_app`), con secretos por variables de entorno.
- **Kubernetes** (`deploy/kubernetes/`): Job de migración, Deployment (sondas `/salud/vivo` y
  `/salud/listo`, `securityContext` no-root y rootfs de solo lectura, recursos), Service, HPA (CPU) e
  Ingress con TLS. Secretos como plantilla (no reales).
- **CI** (`.github/workflows/ci.yml`): además de compilar y testear, **construye la imagen** en cada push.

## Estado

| Punto | Estado |
| --- | --- |
| RLS en todas las tablas con `empresa_id` o `grupo_id` | ✔ (lo comprueba `AislamientoBaseDatosTests`) |
| Rol de aplicación restringido | ✔ script listo (`scripts/sql/rol-aplicacion.sql`) |
| Procesos en segundo plano con un solo ejecutor | ✔ (cerrojo `pg_try_advisory_lock`) |
| Migraciones como paso controlado | ✔ (`AlxorCore.Api --migrar`, rol propietario) |
| Imagen endurecida (no-root + healthcheck) | ✔ (`Dockerfile`) |
| Artefactos de despliegue (Compose prod + Kubernetes) | ✔ (`deploy/`) |
| Build de imagen en CI | ✔ (job `imagen-docker`) |
| Ficheros/copias a almacenamiento de objetos | pendiente (solo las copias del módulo Sistema) |
| Secretos, correo, observabilidad, dominio/TLS | encaje listo; valores dependen del proveedor |
