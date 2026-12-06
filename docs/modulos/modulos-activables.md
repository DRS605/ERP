# Módulos activables por empresa

Permite **encender o apagar módulos concretos por empresa**, por encima del plan de suscripción. Es el
complemento del plan: el **plan** fija la base (qué entra de serie por nivel: Autónomo, Pyme, Empresa) y
los **interruptores** afinan por cliente.

Casos típicos:

- Un cliente con plan Empresa que no quiere ver **Producción** ni **Proyectos** → se apagan para él.
- Habilitar el vertical **Agro** a los clientes del sector aunque su plan no lo incluya de serie.
- Encender una función a un cliente piloto antes que al resto.

Es complementario a los planes, no los sustituye, y es independiente de los **roles/permisos** (que
siguen gobernando qué puede hacer cada usuario).

## Modelo

- **Catálogo** (`CatalogoModulos`): lista fija de módulos activables, cada uno con `clave` (coincide
  con la sección del menú), `nombre`, `grupo`, `planMinimo` (1-3) y `nucleo`. Un módulo **núcleo**
  (Inicio, Ajustes) no se puede desactivar.
- **Override por empresa** (`ModuloEmpresa`): solo existe fila cuando la empresa se aparta del plan.
  `activo = true` fuerza el módulo encendido aunque el plan no lo incluya; `false` lo apaga aunque el
  plan sí lo incluya. Sin fila, manda el plan.

**Activación efectiva** de un módulo = `nucleo` ∨ (hay override ? `override.activo` : `planMinimo ≤ nivelDelPlan`).

## Endpoints

Bajo `/modulos`, autenticados y multiempresa.

| Método | Ruta | Permiso | Qué hace |
| --- | --- | --- | --- |
| `GET` | `/modulos` | autenticado | Todos los módulos con su estado (incluido en plan, activo, personalizado). |
| `GET` | `/modulos/activos` | autenticado | Claves de los módulos activos (lo que usa el menú). |
| `PUT` | `/modulos/{clave}` | `empresa.ajustes` | `{activo:true\|false\|null}`. `null` quita el override y vuelve al plan. |

## Interfaz

- **Ajustes → «Módulos activos»**: interruptores por módulo, agrupados, con el estado respecto al plan
  («según el plan», «forzado», «oculto») y un enlace «volver al plan». Los núcleo salen bloqueados.
- **Menú y navegación**: el menú se pinta solo con los módulos activos (`/modulos/activos`), y la
  navegación (`ir`) y la paleta de comandos (⌘K) **impiden entrar a un módulo apagado**, también por
  enlace directo. Mientras no se ha cargado la lista, se cae al criterio del plan (sin menú vacío).

> El control es a nivel de aplicación (lo que se ofrece y se puede usar en la interfaz). El acceso a la
> API en crudo sigue gobernado por los **roles/permisos**; si se quisiera que estos interruptores fueran
> además una barrera dura de la API, se añadiría como refuerzo.

## Persistencia

Esquema `organizacion`, tabla `modulo_empresa` — única por `(empresa_id, clave)`. Migración
`ModulosActivables`.
