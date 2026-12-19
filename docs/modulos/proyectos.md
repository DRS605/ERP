# Módulo Proyectos

Imputación de costes a **proyectos** para compararlos con el presupuesto: **mano de obra** (personas
× horas × tarifa), **materiales** (valorados según el método de la empresa) y **gastos** directos.
Multiempresa (RLS). Numeración correlativa por empresa y ejercicio.

## Concepto

Un **proyecto** (`Proyecto`) tiene un **presupuesto** (coste objetivo) y acumula **imputaciones**.
Cada imputación (`Imputacion`) es de uno de tres tipos, unificados en una sola línea
(`Importe = Cantidad × CosteUnitario`):

| Tipo | `Cantidad` | `CosteUnitario` | Origen del coste |
|---|---|---|---|
| **ManoObra** | horas | tarifa/hora de la persona | tarifa de la **persona** (módulo Personal) |
| **Material** | unidades | valor unitario del artículo | **método de valoración de la empresa** (estándar / última compra / PMP / FIFO) |
| **Gasto** | 1 | importe | importe directo tecleado |

El **coste real** es la suma de las imputaciones; la **desviación** = `presupuesto − coste real`
(positiva = por debajo del presupuesto). Estados: `Abierto → Cerrado` (reversible) · o `Cancelado`.
Solo un proyecto **abierto** admite imputaciones o su eliminación.

El coste **se congela** en el momento de imputar: la tarifa de la persona y el valor del artículo se
copian en la línea, de modo que un cambio posterior de tarifa o de coste no altera lo ya imputado.

## Reglas (invariantes)

- Nombre obligatorio; presupuesto ≥ 0.
- Horas/cantidad de material **> 0**; coste unitario e importe de gasto **≥ 0**.
- Solo se imputa (o se borra una imputación) con el proyecto **abierto**.
- Un proyecto **cancelado** no se edita, ni se cierra ni se reabre.

## API

| Método | Ruta | Auth | Descripción |
|---|---|---|---|
| `GET` | `/proyectos` | `proyecto.leer` | Lista los proyectos con coste real y desviación. |
| `GET` | `/proyectos/{id}` | `proyecto.leer` | Detalle: imputaciones y subtotales por tipo. |
| `POST` | `/proyectos` | `proyecto.gestionar` | Crea un proyecto. **201** |
| `PUT` | `/proyectos/{id}` | `proyecto.gestionar` | Actualiza nombre, cliente y presupuesto. |
| `POST` | `/proyectos/{id}/cerrar` · `/reabrir` · `/cancelar` | `proyecto.gestionar` | Cambia el estado. |
| `POST` | `/proyectos/{id}/mano-obra` | `proyecto.gestionar` | Imputa horas de una persona (tarifa del módulo Personal). |
| `POST` | `/proyectos/{id}/material` | `proyecto.gestionar` | Imputa material (valorado según el método de la empresa). |
| `POST` | `/proyectos/{id}/gasto` | `proyecto.gestionar` | Imputa un gasto directo. |
| `DELETE` | `/proyectos/{id}/imputaciones/{imputacionId}` | `proyecto.gestionar` | Elimina una imputación. |
| `POST` | `/proyectos/{id}/facturar` | `factura.emitir` | Factura el proyecto al cliente desde lo imputado. **201** |
| `GET` | `/proyectos/rentabilidad` | `proyecto.leer` | Rentabilidad de la cartera: coste, facturado y margen (totales + por proyecto). |

## Facturación y margen

`POST /proyectos/{id}/facturar` genera una **factura real** al cliente del proyecto a partir del coste
imputado **agrupado por tipo** (una línea por mano de obra, materiales y gastos con importe > 0),
aplicando el `PorcentajeMargen` indicado (recargo sobre el coste; 0 = a coste). Reutiliza `EmitirFactura`
(numeración, VeriFactu, vencimientos, contabilización), enlaza la factura al proyecto (`FacturaId`) y
registra el **ingreso** (`ImporteFacturado`, base facturada). Con eso, el **margen real** del proyecto es
`ImporteFacturado − CosteReal` (expuesto en el DTO como `Margen`, null hasta facturar). Si el cliente está en
recargo de equivalencia, la línea de mano de obra (un servicio) no lo lleva; materiales y gastos sí.

Requiere que el proyecto tenga **cliente** (`proyecto.sin_cliente`) y **coste imputado**
(`proyecto.sin_coste`); no se factura dos veces (`proyecto.ya_facturado`) ni un proyecto cancelado.
Si se **anula** su factura, el proyecto se desenlaza (`FacturaId` y `ImporteFacturado` vuelven a vacío
y cero) y se puede facturar de nuevo. Facturación lo pide por `IProyectosFacturacion.LiberarFacturaAsync`.

`GET /proyectos/rentabilidad` agrega la cartera (excluye cancelados y proyectos vacíos): coste total,
facturado total y **margen total** (y % sobre facturado), con el detalle por proyecto. Se muestra como
panel **«Rentabilidad de proyectos»** en el cuadro de mando (*Análisis de gestión*).

## Puertos (fronteras entre módulos)

- `ITarifaPersona` → implementado sobre `IConsultaPersonas` del módulo **Personal** (tarifa/hora).
- `IValoracionArticulos` (puerto del **Núcleo**, implementado por **Inventario**) → coste unitario
  del material según el método de valoración de la empresa.
- `IConsultaArticuloProyectos` → nombre del artículo del **Catálogo** para describir la línea.
- `IProyectosFacturacion` (puerto del **Núcleo**, implementado por **Proyectos**) → lo usa **Facturación**
  (`FacturarProyecto`) para leer los costes facturables y enlazar la factura emitida sin acoplarse a Proyectos.

Proyectos no accede a la base de datos de otros módulos: todo pasa por estos puertos.

## Permisos y roles

- Permisos `proyecto.leer` y `proyecto.gestionar`.
- **Propietario** y **Usuario**: ambos. **Solo lectura**: `proyecto.leer`.

## Persistencia

- Esquema **`proyectos`**: `proyecto` (RLS por empresa; índice único `ux_proyecto_serie` por
  `empresa_id, ejercicio, numero`) y `imputacion` (colección propietaria del proyecto, protegida por
  su FK). Migración `MigracionInicialProyectos`.

## Tests

- **Unitarios**: arranque abierto sin coste, suma de coste real y subtotales por tipo, desviación
  (positiva/negativa), validaciones, bloqueo de imputación en cerrado/cancelado, reapertura y
  recálculo al eliminar.
- **Integración**: imputar mano de obra (4 h × 30 €/h = 120), material (3 × coste estándar 10 = 30) y
  gasto (50) → coste real 200 y desviación 800; eliminar recalcula; rechazo de persona inexistente
  (400) y de imputación a proyecto cerrado (409).

## Interfaz

Entrada de menú **Proyectos**: listado con presupuesto, coste real y desviación (con color según
signo); ficha del proyecto con sus imputaciones y botones para imputar mano de obra, material o
gasto, y para cerrar/reabrir/cancelar.

## Futuro (documentado)

Partes de horas por persona/día, tarifas por periodo o coste-empresa (SS), enlace de los gastos del
proyecto con el módulo Gastos/Compras, y márgenes cuando el proyecto se factura al cliente.
