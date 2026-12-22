# Módulo Lotes y caducidades (trazabilidad alimentaria)

Extensión del módulo **Inventario** que convierte el **lote** en una entidad propia con sus fechas y su procedencia, y añade lo que
un ERP agroalimentario necesita para cumplir la trazabilidad (Reg. UE 178/2002, «paso atrás / paso adelante»), avisar de
caducidades y decidir qué lote sale primero. Multiempresa.

## Reglas en la ficha del artículo (A7a)

En la ficha del artículo, Almacén → «Lotes y caducidad», y en la de la familia, que se las da a sus artículos nuevos. Solo cuentan si el
artículo va por **lote** o por **número de serie**; al quitarle la trazabilidad se vacían.

| Dato | Qué hace |
|---|---|
| **Vida útil** (`VidaUtilDias`) | Al entrar un lote sin caducidad, se le pone la fecha de fabricación (o la de entrada) más estos días. |
| **Días mínimos al servir** (`DiasMinimosVida`) | A un lote le tienen que quedar estos días para servírselo a un cliente. Tiene que ser menor que la vida útil. |
| **Sale primero** (`SalidaLotes`) | El que antes caduca (**FEFO**) o el que antes entró (**FIFO**). |

## La ficha del lote

`Lote`, con identidad empresa · artículo · **código**: el código es el de las existencias y los movimientos. Guarda la **caducidad**, la
**fecha de fabricación**, el **origen** (proveedor y documento, orden de fabricación o partida de campo), el **proveedor**, el **código que
le da el proveedor** si aquí se usa otro, las **observaciones** y la **fecha de la primera entrada**.

Se da de alta con la primera entrada y se completa con las siguientes; una entrada **sin** un dato no borra el que ya se conocía, y una
con una caducidad **distinta** a la del lote se rechaza. Un error en sus fechas se corrige en Caducidades (`PUT /inventario/lotes/{id}`),
que recoloca el lote en el orden de salida.

## Entradas: `EntradasStock`

Todo lo que entra pasa por las mismas reglas: recepción de compra, entrada a mano, fabricación, clasificación, stock inicial de la ficha
e importaciones.

- Un artículo por **lote** no entra sin él. Una entrada puede repartirse en varios lotes, que tienen que **sumar** lo que entra; con uno
  solo no hace falta decir la cantidad.
- Uno por **número de serie** lleva uno por unidad de almacén (una caja de 2 lleva dos), sin repetir y sin que ya esté en el almacén.
- La caducidad no puede ser anterior a la fabricación.

| Dónde | Qué pide |
|---|---|
| Recibir un pedido | Los lotes de cada línea, con su cantidad en la unidad del pedido, o los números de serie. Si un lote llega caducado o sin vida para servirse, se avisa sin impedirlo. |
| Entrada a mano | Lo mismo; al leer una etiqueta GS1 se rellenan el lote, la caducidad y la serie. |
| Terminar una orden de fabricación | El lote de lo fabricado (se propone el número de la orden) y el día en que se fabricó. |
| Alta de un artículo con stock inicial | El lote y su caducidad. |
| Importar existencias | Una fila por lote; sin él, la fila se rechaza y se dice cuál es. |
| Importar facturas de proveedor | Columnas de lote y caducidad; lo que no puede entrar se dice, línea a línea. |

El albarán de compra guarda sus lotes: el detalle del pedido enseña sus recepciones con lo que entró en cada una.

## Salidas: `ReglaReparto`

Sale primero lo que diga la ficha del artículo, y lo que no tiene caducidad o lote, al final. A igualdad, el almacén del documento, la
fecha de entrada, la ubicación por código y el lote. Lo que se queda fuera depende de para qué sale:

| Salida | Lotes que no usa |
|---|---|
| A un cliente: factura, ticket, albarán, reserva servida, picking | Los **caducados** y los que tienen menos vida que los días mínimos. |
| Componentes de una fabricación | Los caducados. |
| Merma, ajuste o salida a mano | Ninguno: suele ser justo lo que se tira. |

Quien pide un lote concreto lo saca aunque esté caducado. Un lote caduca el día **siguiente** a su fecha: el que caduca hoy aún sale. Si
con lo que se puede servir no basta, una venta o una entrega no se bloquea, porque ya es un hecho: sale lo que tiene poca vida y, si aún falta, el
almacén queda en negativo; de lo caducado no sale nunca. El picking a mano sí se niega. Las reservas, la
disponibilidad de una orden de fabricación y el plan de picking tampoco cuentan con él, y el plan dice cuánto deja fuera y por qué.

## Consultas

- `GET /inventario/caducidades?dias=30`: lotes con stock que caducan en esos días, los ya caducados y los que **ya no se pueden servir**
  por los días mínimos, con su procedencia. Pantalla Almacén → Caducidades y valoración.
- `GET /inventario/fefo/{productoId}?almacenId=`: los lotes de un artículo en el orden en que saldrían; los que no se sirven, marcados y al final.
- `GET /inventario/trazabilidad/{productoId}?lote=`: existencias, movimientos (entradas = paso atrás, salidas = paso adelante) y ficha del lote.
- Permisos: `inventario.leer`; corregir un lote, `inventario.gestionar`.

## Persistencia

- Tabla `inventario.lote` (migraciones `LotesConCaducidad` y `FichaLoteCompleta`). Índices: único por empresa · artículo · código, y por
  empresa · caducidad.
- `ReglasLote` en Catálogo (artículo y familia), `LotesAlbaranCompra` en Compras y `LotesOrdenFabricacion` en Producción.

## Tests

- **Unitarios**: `ReglaRepartoTests`, `EntradasStockTests`, `LoteTests`, `FamiliaValoresDefectoTests`.
- **Integración**: `LotesArticuloTests` (ficha y familia, stock inicial, recepción en dos lotes y con series, venta con días mínimos,
  corrección, fabricación e importaciones), `LotesCaducidadEndpointsTests`, `FefoCaducadosYRecuentoTests`.
- **Interfaz**: `lib/lotes.test.ts`, `pages/lotes.test.tsx`, `clasica/lotesArticulo.test.ts`.

Quedan para el módulo de Almacén el bloqueo o cuarentena de un lote, la baja por caducidad y el listado general de lotes.
