# Roles a medida (segregación de funciones)

Más allá de los tres roles predefinidos, cada empresa puede **definir sus propios roles** con el
subconjunto de permisos que quiera, para separar funciones: «Almacén» (solo inventario/recepción),
«Comercial» (facturas y clientes, sin contabilidad), «Contable» (contabilidad e informes, sin emitir
facturas ni gestionar usuarios), etc. Es lo que una empresa mediana con procesos claros espera.

## Modelo

- **Permisos**: ya eran granulares (`Permisos`, ~30 códigos por área). `CatalogoPermisos` añade su
  **nombre y grupo** legibles, para componer roles en la interfaz y validar.
- **Roles predefinidos** (`Rol`, no editables): `propietario` (todo), `usuario` (operativa) y
  `solo_lectura` (consulta + exportar). Sirven de presets.
- **Roles a medida** (`RolPersonalizado`, por empresa): nombre único + lista de permisos. Tabla
  `rol_personalizado` (esquema `organizacion`).
- **Membresía**: `rol_codigo` guarda o un código predefinido o el **id** de un rol a medida (la columna
  se amplió a 64 para admitir el GUID).

## Resolución de permisos

`ResolverRol` unifica ambos tipos: dado (empresa, código) devuelve nombre + permisos efectivos,
resolviendo el código como predefinido o, si es un GUID, como rol a medida de la empresa. Lo usan:

- **Selección de empresa**: al seleccionar, el token se emite con los permisos efectivos del rol. El
  resto del sistema autoriza con el claim `permiso` (sin cambios).
- **Gestión de miembros**: invitar y cambiar de rol aceptan tanto predefinidos como a medida.

La consulta de roles **ignora el filtro multiempresa** (acota por `empresaId` de forma explícita),
porque la resolución ocurre al seleccionar empresa, cuando todavía no hay empresa en el contexto.

## Reglas

- Nombre de rol único por empresa (sin distinguir mayúsculas) y al menos un permiso válido.
- Los permisos desconocidos se descartan al guardar.
- No se puede borrar un rol que esté **en uso** por algún miembro activo.
- Los tres predefinidos no se editan ni se borran.

## Endpoints

| Método | Ruta | Permiso | Qué hace |
| --- | --- | --- | --- |
| `GET` | `/permisos` | `usuario.gestionar` | Catálogo de permisos (código, nombre, grupo). |
| `GET` | `/roles` | `usuario.gestionar` | Roles asignables (predefinidos + a medida). |
| `POST` | `/roles` | `usuario.gestionar` | Crea un rol a medida. |
| `PUT` | `/roles/{id}` | `usuario.gestionar` | Edita un rol a medida. |
| `DELETE` | `/roles/{id}` | `usuario.gestionar` | Borra un rol a medida (si no está en uso). |

La asignación de rol a un usuario sigue por `/usuarios/invitar` y `/usuarios/{id}/rol`, que ahora
aceptan el id de un rol a medida como código.

## Interfaz

- **Ajustes → «Roles y permisos»**: lista de roles (predefinidos marcados «no editable»; a medida con
  editar/borrar) y alta/edición con los permisos agrupados por área en casillas.
- **Ajustes → «Usuarios y permisos»**: el desplegable de rol de cada usuario y el de invitación
  incluyen los roles a medida.

## Lectura de maestros y «gestionar implica leer»

Para que la segregación sea estricta, los **endpoints de lectura de maestros** exigen ahora su permiso
concreto en vez de aceptar a cualquier usuario autenticado:

- Artículos y familias → `producto.leer`; clientes → `cliente.leer`; proveedores → `compra.leer`;
  actividades de negocio → `actividad.leer`; centros de coste → `contabilidad.leer`; reglas de
  aprobación → `aprobacion.configurar`. Las divisas y sus tipos de cambio los lee cualquiera: hacen falta en
  tarifas, proveedores y documentos.
- `compra.solicitar` permite hacer solicitudes de compra y ver las propias, sin leer las compras ni los proveedores.

Para no retirar accesos que los roles ya tenían de hecho, la resolución de permisos aplica una regla de
**lectura implícita** (`Permisos.ConLecturaImplicita`): quien puede **gestionar** un área puede también
**leerla** (`producto.gestionar` ⇒ `producto.leer`, etc.). Se aplica tanto a los roles predefinidos como
a los roles a medida, de modo que endurecer las lecturas no rompe los roles existentes.

## Auditoría de endpoints

Tras la auditoría, **309** endpoints exigen un permiso concreto y solo quedan con `RequireAuthorization()`
(cualquier autenticado) los que lo son por diseño: alta y selección de empresa (previos al contexto de
empresa), perfil y 2FA del propio usuario, catálogos de referencia (tipos de IVA, catálogo de módulos),
la consola de plataforma (con su propia comprobación de administrador) y las operaciones de aprobación
(`/aprobaciones/requiere` y `/solicitudes`), cuya segregación se garantiza dentro del módulo
(el aprobador debe ser distinto del solicitante).
