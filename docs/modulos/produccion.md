# Módulo Producción

Fabricación de artículos compuestos mediante **órdenes de fabricación (OF)**, apoyadas en la **lista
de materiales** del Catálogo y en el **montaje** del Inventario. Multiempresa (RLS).

## Concepto

Una **orden de fabricación** (`OrdenFabricacion`) fabrica una cantidad de un **artículo compuesto**.
Al crearse se toma una **instantánea de su lista de materiales** (los componentes y las cantidades
necesarias, ya explosionadas por la cantidad a fabricar) para poder planificar. Estados:

`Planificada → EnCurso → Terminada` · o `Cancelada` (antes de terminar).

Al **terminar** la orden se ejecuta el **montaje** en el Inventario: se **consumen del almacén** los
componentes y se **da entrada** del artículo fabricado, todo en una única transacción. Si falta stock
de algún componente, el montaje falla y la orden no se termina. Los componentes salen del hueco y del lote que toque, sin usar lo caducado.

Si lo fabricado va por **lotes**, entra en el que se diga al terminar (se propone el número de la orden, `OF2026/0007`), con la caducidad
que se indique o la de su vida útil desde el día de fabricación; si lleva **número de serie**, hace falta uno por unidad. La orden guarda
con qué lotes terminó y el lote, de qué orden viene. La fecha de fabricación puede ser anterior a hoy, no futura.

**Lo que cuesta** (AL6b): al terminar se suma lo que valen los componentes gastados y los **otros costes** que se digan (mano de obra, energía…), y lo
fabricado entra en el almacén a ese coste por unidad. La orden lo guarda y se ve en la lista. Un montaje sin orden admite lo mismo. Lo fabricado antes
de AL6b no lo tiene: sigue valiendo como hasta entonces.

Numeración correlativa **por empresa y ejercicio** (índice único `ux_orden_serie`).

## Reglas (invariantes)

- La cantidad a fabricar debe ser **> 0**.
- Solo se pueden crear órdenes de artículos **compuestos** (con lista de materiales); si no, 400.
- No se termina dos veces ni se termina/cancela una orden ya terminada.
- El consumo de componentes respeta el stock disponible (lo valida el montaje de Inventario).

## API

| Método | Ruta | Auth | Descripción |
|---|---|---|---|
| `GET` | `/produccion/ordenes` | `produccion.leer` | Lista las órdenes de fabricación. |
| `GET` | `/produccion/ordenes/{id}` | `produccion.leer` | Obtiene una orden. |
| `GET` | `/produccion/ordenes/{id}/disponibilidad` | `produccion.leer` | Stock de los componentes: necesario, lo que hay sin caducar en el almacén de la orden y lo que falta; y cómo se lleva el lote de lo fabricado. |
| `POST` | `/produccion/ordenes` | `produccion.gestionar` | Crea una orden (planifica la lista de materiales). **201** |
| `POST` | `/produccion/ordenes/{id}/iniciar` | `produccion.gestionar` | Pasa a EnCurso. |
| `POST` | `/produccion/ordenes/{id}/terminar` | `produccion.gestionar` | Consume componentes y produce el artículo. Cuerpo opcional: `fecha`, `lotes` y `otrosCostes`. |
| `POST` | `/produccion/ordenes/{id}/cancelar` | `produccion.gestionar` | Cancela la orden. |

## Composición (fronteras entre módulos)

- La lista de materiales se lee del **Catálogo** por el puerto `IConsultaListaMateriales` (sobre
  `ObtenerComposicion`); Producción no accede a su base de datos.
- El consumo/producción de stock se hace por el puerto `IMontajeProduccion`, implementado sobre el
  **montaje** del Inventario (`MontajeArticulo`). No es una transacción única entre módulos: cada
  módulo guarda su parte (mejora futura, *outbox*).
- La **disponibilidad de componentes** cruza el plan de la orden con el stock sin caducar de su almacén, por el mismo puerto.

## MRP ligero: la producción alimenta las compras

La **demanda de componentes** de las órdenes abiertas (planificadas o en curso) se expone por el puerto
`IDemandaProduccion` (lo implementa Producción). Compras la suma a la demanda de ventas al calcular la
[reposición](compras.md) (`GET /compras/reposicion`): así cuenta tanto lo que se vende como lo que hay que
fabricar, contra lo que hay y lo ya pedido a proveedor. Lo que falte de un componente se convierte en un encargo
a su proveedor habitual. Lo que darán las órdenes abiertas también cuenta: no se compra lo que ya se está fabricando,
y un artículo con escandallo se puede mandar fabricar desde la propia pantalla de Reposición.

## Persistencia

- Esquema **`produccion`**: `orden_fabricacion` (RLS por empresa) y `componente_plan` (colección
  propia con la instantánea de la lista de materiales). Migración `MigracionInicialProduccion`. Los lotes con que terminó, en
  `orden_fabricacion.lotes` (jsonb), migración `LotesOrdenFabricacion`. Lo que ha costado, en
  `coste_componentes` y `otros_costes`, migración `CosteDeLoFabricado`.

## Tests

- **Unitarios**: explosión de la lista de materiales al crear, validaciones (cantidad, sin
  componentes) y ciclo de estados (iniciar/terminar/cancelar).
- **Integración**: fabricar 10 «mesas» (1 tabla + 4 patas) consume 10 tablas y 40 patas y produce 10
  mesas en el almacén; y que no se puede crear una orden de un artículo no compuesto (400).

## Futuro (documentado)

Partes de trabajo y consumo real vs. plan, escalado de tiempos/costes por operación, e imputación a
**proyectos** (siguiente incremento).
