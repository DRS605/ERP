# Seguridad y operación

Endurecimiento de la plataforma en seis frentes: verificación en dos pasos, separación de los datos de
cada empresa en la base de datos, limitación de peticiones en autenticación, comprobaciones de salud, cabeceras de seguridad e identificador de
correlación en las trazas.

## Verificación en dos pasos (2FA / TOTP)

Segundo factor basado en tiempo (**TOTP**, RFC 6238, HMAC-SHA1, 6 dígitos, ventana de 30 s),
compatible con Google Authenticator, Authy, 1Password, etc. El secreto se guarda en el usuario
(Base32) y **nunca** viaja tras la activación; los **códigos de recuperación** se guardan solo como
hash SHA-256.

Flujo:

1. `POST /auth/2fa/preparar` (autenticado) → genera el secreto y el URI `otpauth://` (aún **no** activo).
2. El usuario lo añade a su app y `POST /auth/2fa/activar` con un código válido → se activa y devuelve
   **8 códigos de recuperación** (una sola vez).
3. `GET /auth/2fa` consulta el estado; `POST /auth/2fa/desactivar` lo apaga.

En el **login en dos pasos**: si el usuario tiene 2FA activo, `POST /auth/login` sin código responde
`{ requiere2fa: true }` sin emitir token; repitiendo el login con `codigo` (un TOTP **o** un código de
recuperación, que se consume) se completa y se emite el token. La contraseña se revalida en cada
intento, por lo que el flujo no necesita estado de servidor.

La lógica TOTP vive en el dominio (`Totp`) y las invariantes del 2FA en el agregado `Usuario`
(`PrepararDobleFactor`, `ActivarDobleFactor`, `VerificarSegundoFactor`, `DesactivarDobleFactor`), sin
dependencias de framework.

**Interfaz**: la clásica y la SPA piden el código en el login cuando hace falta; Ajustes → «Seguridad»
permite activar (con secreto + códigos de recuperación) y desactivar el 2FA.

## Separación de los datos de cada empresa

Dos barreras independientes. La primera es el filtro global de EF Core (`DbContextEmpresaBase`). La segunda es la
**Row-Level Security** de PostgreSQL: aunque una consulta se escriba mal, la base de datos no devuelve ni deja escribir
filas de otra empresa o de otro grupo.

**El rol.** PostgreSQL no aplica la RLS a los superusuarios, y la instalación en un equipo se conecta con `postgres`. Por
eso, al arrancar (`RolDatos`), la aplicación crea el rol `alxor_app` si falta —sin superusuario, sin `BYPASSRLS` y sin
permiso para conectarse—, le da permiso de lectura y escritura sobre las tablas y cada conexión pasa a ese rol. No hay que
configurar nada. Las migraciones y las copias de seguridad siguen con el usuario de la conexión. En cloud la conexión ya usa
un rol restringido y no cambia nada. Si el usuario tiene `BYPASSRLS` sin ser superusuario, se avisa en el registro.

**La sesión.** `InterceptorEmpresa` fija en cada conexión `app.empresa_actual`, `app.grupo_actual`, `app.usuario_actual` y
`app.lectura_global`. Solo actúa si la conexión la abre EF: con ADO.NET hay que abrirla con `Database.OpenConnectionAsync`.

**Las reglas** (`RlsSql`, en la migración que crea la tabla):

| Tablas | Se ven y se escriben |
| --- | --- |
| Con `empresa_id` | Las de la empresa activa (`Activar`). |
| Con `grupo_id` | Las del grupo activo (`ActivarPorGrupo`). |
| Almacenes y ubicaciones | Los de la empresa y los compartidos del grupo (`ActivarCompartible`). |
| `terceros.condiciones_tercero_empresa` | Las de las empresas del grupo: al quitar un tercero se tocan las de todas (`ActivarPorEmpresasDelGrupo`). |
| `organizacion.ajuste` | Los del grupo y los de la empresa activa. |
| `organizacion.empresa` | Se escribe la activa; se leen las del grupo y aquellas a las que el usuario tiene acceso. |
| `organizacion.membresia`, `rol_personalizado` | Las de la empresa activa; además, cada usuario lee sus accesos y los roles de sus empresas (se necesitan para elegir empresa). |

**Lecturas de todas las empresas.** Cuatro preguntas no son de ninguna empresa: si un NIF ya está dado de alta, de quién es
una clave de API, qué empresas tienen webhooks pendientes y cuáles tienen facturas periódicas por emitir. Se hacen dentro de
`using (LecturaGlobal.Abrir())`, que solo abre cuatro tablas (`empresa`, `clave_api`, `entrega_webhook` y
`factura_recurrente`) y solo para leer.

**Tablas de detalle.** Las líneas y otros detalles sin `empresa_id` ni `grupo_id` (por ejemplo `contabilidad.apunte` o
`catalogo.precio_proveedor_articulo`) no tienen política propia: se llega a ellas desde su cabecera, que sí la tiene. Una consulta
SQL a mano sobre una de ellas tiene que unirla con su cabecera.

**Añadir una empresa a un grupo** (`POST /empresas` con `grupoId`) exige estar en una empresa de ese grupo y tener
`empresa.ajustes`; si no, `403 grupo.sin_acceso`. Entrar en un grupo da acceso a todos sus maestros.

`AislamientoBaseDatosTests` recorre todas las tablas con `empresa_id` o `grupo_id`: mete una fila en cada una y comprueba que
desde otra empresa, desde otro grupo o sin empresa no se ve, no se borra y no se da de alta. Una tabla nueva sin su regla la
hace fallar. Toda la batería de integración corre con el rol restringido.

## Limitación de peticiones (rate limiting)

Los endpoints sensibles a fuerza bruta — `POST /auth/login` y `POST /auth/recuperar` — usan una
política de ventana fija **particionada por IP**. Superado el cupo se responde **429**. La descarga de un DeCA sin
identificarse (`GET /deca/{empresa}/{clave}`) tiene el suyo. Configurable:

```
"Seguridad": { "RateLimitPeticiones": 10, "RateLimitDescargas": 60, "RateLimitVentanaSegundos": 60 }
```

**Detrás de un proxy**, todas las peticiones llegan con la IP del proxy y comparten el cupo. Con la variable de entorno
`ASPNETCORE_FORWARDEDHEADERS_ENABLED=true` se toma la del cliente (`X-Forwarded-For`). Actívala solo si nadie llega al ERP sin
pasar por el proxy: si no, cualquiera podría escribir la IP que quisiera.

## Health checks (operación)

- `GET /salud/vivo` — *liveness*: responde 200 si el proceso está vivo (sin comprobaciones).
- `GET /salud/listo` — *readiness*: comprueba que **PostgreSQL** responde (`CanConnect`); 200 si está
  listo para recibir tráfico. Ambos anónimos, para sondas de Kubernetes/orquestador. Se mantiene el
  `GET /salud` original.

## Cabeceras de seguridad

Un middleware añade a toda respuesta: `X-Content-Type-Options: nosniff`, `X-Frame-Options: SAMEORIGIN`
y `Content-Security-Policy: frame-ancestors 'self'` (anti-clickjacking: ninguna web de otro origen puede
enmarcar la aplicación; la propia sí, porque la interfaz clásica abre la ficha React de cliente y de
proveedor en un marco, ver `docs/frontend-spa.md`), `Referrer-Policy: strict-origin-when-cross-origin`,
`Cross-Origin-Opener-Policy: same-origin` y `Permissions-Policy` (solo `camera=(self)` para el TPV; el
resto deshabilitado). En producción se activa además **HSTS**. La CSP solo lleva `frame-ancestors`; no se fija
una **CSP** estricta de scripts todavía porque la interfaz clásica usa código en línea; la SPA (sin
*inline*) podrá adoptarla más adelante.

## Identificador de correlación

Un middleware asigna a cada petición un **`X-Correlation-Id`** (el entrante si llega, o uno nuevo), lo
incorpora al ámbito de logging —así aparece en todas las trazas de la petición— y lo devuelve en la
respuesta, facilitando el diagnóstico en producción.

## Tests

- **Unitarios** (dominio): `Totp` (cálculo/verificación de 6 dígitos, ventana de tolerancia, rechazo de
  códigos mal formados, URI otpauth) y `Usuario` (preparar/activar/desactivar 2FA, TOTP y consumo de
  código de recuperación); y el caso de uso `IniciarSesion` con 2FA (reto sin código, éxito con código,
  fallo con código incorrecto).
- **Integración**: `/salud/vivo` y `/salud/listo`; cabeceras de seguridad presentes; el
  `X-Correlation-Id` se devuelve y se respeta el entrante; flujo 2FA extremo a extremo (preparar →
  activar → login pide código → login con TOTP → login con código de recuperación); y el **429** al
  superar el cupo de login (fábrica aislada con límite bajo).
