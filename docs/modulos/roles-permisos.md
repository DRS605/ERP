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

## Pendiente relacionado

Conviene una **auditoría de los permisos de cada endpoint**: algunos usan solo `RequireAuthorization()`
(cualquier usuario autenticado) en vez de exigir un permiso concreto. Para que la segregación de
funciones sea estricta, hay que revisarlos uno a uno.
