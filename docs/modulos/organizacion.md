# Módulo Organización

Segundo módulo de ALXOR Core. Introduce el **tenant** (empresa), las **membresías** que ligan a los
usuarios con sus empresas y roles, y las **series de numeración**. Aquí vive la **infraestructura
multiempresa** que usarán todos los módulos posteriores.

## Responsabilidades

- Crear y consultar **empresas** (el usuario que la crea es su **Propietario**).
- **Seleccionar la empresa activa**: emite un nuevo JWT con el alcance de la empresa (empresa, rol y
  permisos), que el resto de módulos usan para autorizar y aislar datos.
- Gestionar **series de numeración** y ofrecer la **numeración correlativa** a otros módulos.
- Guardar los **datos de cobro** de la empresa —IBAN e **identificador de acreedor SEPA**— que usa
  Tesorería para generar las remesas de adeudos domiciliados (`PUT /empresas/actual/cobro`,
  caso de uso `ActualizarDatosCobro`, permiso `empresa.ajustes`).

## Multiempresa (cómo funciona)

1. Tras `login`, el usuario tiene un token **sin empresa**. Con `GET /empresas` ve sus empresas y con
   `POST /empresas/{id}/seleccionar` obtiene un token **con empresa activa** (claims `empresa_id`,
   `rol` y varios `permiso`).
2. `ContextoEmpresaHttp` lee `empresa_id` del token en cada petición.
3. `DbContextEmpresaBase` (proyecto `AlxorCore.Persistencia`) aplica un **filtro global** por
   `empresa_id` a toda entidad `IEntidadEmpresa`: es imposible olvidar el filtrado.
4. `InterceptorEmpresa` fija la empresa, el grupo y el usuario en la conexión para que la **Row-Level Security**
   de PostgreSQL actúe como segunda barrera.

> EF Core **no** filtra `empresa` ni `membresia` (son las tablas que definen el tenant y su acceso), pero la base de
> datos sí: cada usuario lee sus accesos y las empresas a las que puede entrar, y solo se escribe en la activa. Por eso
> `CrearEmpresa` deja la empresa nueva como activa antes de guardarla.

### Nota sobre RLS y el rol de base de datos

La RLS solo surte efecto con un rol **sin** superusuario ni BYPASSRLS. En cloud la aplicación se conecta con uno; en un
equipo, en desarrollo y en las pruebas se conecta con `postgres` y trabaja con `alxor_app`, que crea al arrancar. Ver
`docs/seguridad.md`.

## El día y la hora de la empresa

«Hoy» es el día **en el domicilio de la empresa**, no el de UTC: a las 00:30 de una noche de verano, en UTC todavía son las 22:30 del día anterior, y
en Nochevieja además cambia el ejercicio.

- **Zona** (`ZonaHoraria`): la península, o Canarias si el código postal empieza por 35 o 38. No hay que configurarla: sale del domicilio (*Ajustes →
  Empresa*) y al cambiarlo cambia en el acto. `GET /empresas` y `/empresas/actual` la devuelven en `zona`. El horario de verano se calcula con la
  regla europea, sin depender de las zonas instaladas en el equipo.
- **`IReloj`** es la única fuente: `Hoy` (el día, para fechas de documentos, vencimientos, series y periodos), `Ahora` (la hora con su huso, para lo que
  se imprime o se declara) y `AhoraUtc` (el instante, para lo que se guarda: `CreadoEn`, caducidad de tokens…). En una petición lleva la zona de la
  empresa de la sesión (`MiddlewareZonaHoraria`), y en un proceso en segundo plano, la que fija `FijarEmpresaAsync`. Lo que no es de ninguna empresa,
  como la copia diaria, va con la hora de la península (`RelojSistema`).
- **Pantallas**: calculan con la misma zona, esté donde esté el ordenador. En React, `lib/hoy.ts` (`hoyIso`, `anioActual`, `masDias`, `inicioDeMes`,
  `finDeMes`) y `fecha` / `fechaHora` de `lib/format`; en la clásica, `hoyIso`, `anioActual`, `masDias`, `fdate` y `fHora`. `fecha` y `fdate` admiten
  un día suelto o un instante, que llevan al día de la empresa.
- **Dos pruebas lo guardan**: `PoliticaFechasTests` en el servidor y `politicaFechas.test.ts` en las interfaces fallan si alguien vuelve a sacar el día de
  UTC o del reloj del equipo.

## Numeración correlativa

`IServicioNumeracion.SiguienteAsync(empresa, tipo, ejercicio, prefijo?)` asigna el siguiente número
con un `UPDATE ... RETURNING` **atómico** (bloqueo de fila), evitando duplicados y carreras. Si no se
indica `prefijo` usa la serie por defecto (`FA`); en cualquier caso crea la serie de forma
**perezosa** si no existe, de modo que cada nuevo ejercicio (y cada serie: `FA`, `R`, `T`…) obtiene
su propio contador. Lo consume Facturación: al emitir una factura se puede elegir la **serie**
(`EmitirFacturaComando.Serie`), y cada serie numera de forma correlativa e independiente.

> Compromiso conocido: el número se confirma de inmediato. Si la creación del documento fallara
> después, podría quedar un hueco. Se asigna como último paso antes de guardar para minimizar la
> ventana; una numeración 100 % sin huecos ante fallos (misma transacción documento+serie) es una
> mejora futura documentada.

## API

| Método | Ruta | Auth | Descripción |
|---|---|---|---|
| `POST` | `/empresas` | JWT | Crea empresa (el usuario pasa a Propietario). **201**. Con `grupoId`, solo desde una empresa de ese grupo y con `empresa.ajustes`; si no, **403** `grupo.sin_acceso`. |
| `GET` | `/empresas` | JWT | Lista las empresas del usuario, con su rol. |
| `POST` | `/empresas/{id}/seleccionar` | JWT | Devuelve un token con el alcance de la empresa. |
| `GET` | `/empresas/actual` | JWT + empresa | Empresa activa. |
| `PUT` | `/empresas/actual/modalidad-facturacion` | permiso `empresa.ajustes` | Modalidad del sistema de facturación: `NoVerifactu` (por defecto), `Verifactu` o `Sii`. Decide el QR de cotejo y la leyenda «VERI*FACTU» de facturas y tickets (ver `facturacion.md`). |
| `GET` | `/series` | JWT + empresa | Series de la empresa activa. |
| `POST` | `/series` | permiso `empresa.ajustes` | Crea una serie. |
| `GET` | `/usuarios` | permiso `usuario.gestionar` | Miembros de la empresa (usuario + rol). |
| `POST` | `/usuarios/invitar` | permiso `usuario.gestionar` | Invita a un usuario con un rol. |
| `POST` | `/usuarios/{id}/rol` | permiso `usuario.gestionar` | Cambia el rol de un miembro. |
| `POST` | `/usuarios/{id}/revocar` | permiso `usuario.gestionar` | Revoca el acceso de un miembro. |

## Gestión de usuarios (membresías)

Los endpoints `/usuarios` (en `EndpointsUsuarios`) **orquestan** Identidad y Organización: listar los
miembros de la empresa activa (membresía + datos del usuario), **invitar** (si el correo no existe se
crea el usuario con una contraseña aleatoria y un token de restablecimiento para que fije la suya),
**cambiar el rol** y **revocar** el acceso. Los roles son Propietario, Usuario y Solo lectura
(`AlxorCore.Nucleo.Autorizacion.Rol`). No puedes revocarte a ti mismo.

## Modelo y persistencia

- Esquema **`organizacion`**: `empresa`, `membresia`, `serie_numeracion`.
- `Nif` (value object) valida DNI, NIE y CIF con su dígito/letra de control.
- Índices únicos: `empresa.nif`, `(membresia.usuario_id, empresa_id)`,
  `(serie.empresa_id, tipo_documento, ejercicio, prefijo)`.
- Migración: `MigracionInicialOrganizacion` (incluye la activación de RLS sobre `serie_numeracion`).

## Autorización compartida

Los roles y permisos viven en el Núcleo (`AlxorCore.Nucleo.Autorizacion`) porque los comparten
Identidad (emisión del token), Organización (resolución de permisos al seleccionar empresa) y la API
(policies `RequierePermiso`).

## Tests

- **Unitarios**: `Nif` (DNI/NIE/CIF válidos e inválidos), `SerieNumeracion` (correlatividad y
  formato), `Empresa` y `Membresia`.
- **Integración**: crear → listar → seleccionar → consultar empresa; crear/listar series; y
  **aislamiento multiempresa** (un usuario no puede seleccionar ni ver la empresa de otro).
