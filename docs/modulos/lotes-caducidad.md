# Módulo Lotes y caducidades (trazabilidad alimentaria)

Extensión del módulo **Inventario** que convierte el **lote** en una entidad propia con sus fechas y su procedencia, y añade lo que
un ERP agroalimentario necesita para cumplir la trazabilidad (Reg. CE 178/2002, «paso atrás / paso adelante»), avisar de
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
con una caducidad **distinta** a la del lote se rechaza. Un error en sus fechas se corrige en su ficha (`PUT /inventario/lotes/{id}`),
que recoloca el lote en el orden de salida.

### Pantalla Lotes (AL2)

**Almacén → Lotes** (`/lotes`) lista los que tienen existencias, y si se quiere también los agotados: su procedencia, cuándo entraron y
caducan, si se pueden servir y por qué no, lo que hay, lo reservado y lo que valen. Se busca por el lote, el del proveedor, el artículo, la
procedencia o las observaciones, y se filtra por almacén, por caducidad y por los bloqueados. Enseña hasta 2.000 y avisa si hay más. Se
eligen varios para bloquearlos, desbloquearlos o sacar sus etiquetas.

La **ficha** (`/lotes/{id}`) se abre también desde las existencias del artículo, las del almacén y Caducidades: Datos, Trazabilidad,
Existencias (con las reservas a su nombre), Movimientos (con lo que quedaba tras cada uno) y Bloqueos.

## Bloqueos y cuarentenas (AL2)

| Tipo | Cuándo |
|---|---|
| **Cuarentena** | A la espera de un análisis o de un visto bueno. Puede llevar su último día y entonces acaba sola. |
| **Bloqueo** | No está en condiciones de salir. Hasta que se levanta. |
| **Retirada del mercado** | Además hay que recuperar lo vendido: en la trazabilidad está a quién avisar. |

- Un lote bloqueado **no se sirve, ni se reserva, ni se gasta en una fabricación**, ni aunque el documento pida justo ese lote. A mano se
  puede traspasar, contar y sacar eligiéndolo. Lo que se devuelve vuelve al lote, que sigue bloqueado.
- El **motivo** es obligatorio, y al levantarlo el **resultado** o quién lo autoriza. Todo queda en el historial con quién y cuándo; un
  bloqueo nuevo sustituye al que hubiera.
- Varios a la vez: todos o ninguno, 500 como mucho. Se avisa de los que tienen reservas.
- La cuarentena de entrada de todo lo que llega se consigue con un almacén cuya ubicación de entrada sea de tipo **Cuarentena** (AL1).

## Trazabilidad de principio a fin (AL2)

`GenerarTrazabilidadLote` (Informes) junta lo que sabe el almacén con las compras y las ventas:

- **De dónde viene**: proveedor con su teléfono y correo, su lote, cada entrada con nuestro albarán y el suyo.
- **Hecho con** y **usado para hacer**: a través de todas las fabricaciones y clasificaciones, con el lote de cada paso (hasta 12 niveles y
  1.000 pasos; si no caben, lo dice). Lo que une una fabricación es `operacion_id`, que llevan todos sus movimientos.
- **A quién ha llegado**: los clientes, con su contacto, lo que se llevó cada uno (descontado lo que devolvió) y en qué documentos, del
  propio lote y de todo lo que lo lleva dentro.
- **Lo que queda**, del lote y de lo hecho con él, que se puede **bloquear de una vez** como retirada.
- **Balance**: lo que entró = vendido + fabricación + consumos y ajustes + lo que queda. Si no cuadra dice cuánto está **sin justificar**
  (existencias antiguas cargadas sin movimiento).

Se imprime en PDF, y en CSV con `datos.exportar`. Es lo que pide una inspección (Reg. CE 178/2002, art. 18) y con lo que se avisa en una retirada (art. 19).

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

Lo **bloqueado** no sale en ninguna de las dos primeras, y a mano solo si se elige. Quien pide un lote concreto lo saca aunque esté caducado. Un lote caduca el día **siguiente** a su fecha: el que caduca hoy aún sale. Si
con lo que se puede servir no basta, una venta o una entrega no se bloquea, porque ya es un hecho: sale lo que tiene poca vida y, si aún falta, el
almacén queda en negativo; de lo caducado no sale nunca. El picking a mano sí se niega. Las reservas, la
disponibilidad de una orden de fabricación y el plan de picking tampoco cuentan con él, y el plan dice cuánto deja fuera y por qué.

## Consultas

- `GET /inventario/caducidades?dias=30`: lotes con stock que caducan en esos días, los ya caducados y los que **ya no se pueden servir**
  por los días mínimos o porque están bloqueados, con su procedencia y lo que valen. Pantalla Almacén → Caducidades y valoración.
- `GET /inventario/lotes?texto=&productoId=&almacenId=&proveedorId=&caducaDesde=&caducaHasta=&agotados=&bloqueados=`: la lista de lotes.
- `GET /inventario/lotes/{id}`: la ficha con existencias, reservas, movimientos y bloqueos.
- `POST /inventario/lotes/bloquear` y `/desbloquear`: varios a la vez.
- `GET /inventario/lotes/{id}/trazabilidad`, `.pdf` y `.csv`.
- `GET /inventario/fefo/{productoId}?almacenId=`: los lotes de un artículo en el orden en que saldrían; los que no se sirven, marcados y al final.
- `GET /inventario/trazabilidad/{productoId}?lote=`: existencias, movimientos (entradas = paso atrás, salidas = paso adelante) y ficha del lote.
- Permisos: `inventario.leer`; corregir y bloquear lotes, `inventario.gestionar`; el CSV, además `datos.exportar`.

## Persistencia

- Tabla `inventario.lote` (migraciones `LotesConCaducidad` y `FichaLoteCompleta`). Índices: único por empresa · artículo · código, y por
  empresa · caducidad.
- Tabla `inventario.lote_bloqueo` y columna `operacion_id` en `movimiento_inventario` (migración `BloqueoDeLotes`). La migración crea la
  ficha de los lotes antiguos que no la tenían y une los movimientos de las fabricaciones y clasificaciones ya hechas por su documento y su día.
- `ReglasLote` en Catálogo (artículo y familia), `LotesAlbaranCompra` en Compras y `LotesOrdenFabricacion` en Producción.

## Tests

- **Unitarios**: `ReglaRepartoTests`, `EntradasStockTests`, `LoteTests`, `BloqueoLoteTests`, `FamiliaValoresDefectoTests`.
- **Integración**: `LotesArticuloTests` (ficha y familia, stock inicial, recepción en dos lotes y con series, venta con días mínimos,
  corrección, fabricación e importaciones), `LotesCaducidadEndpointsTests`, `FefoCaducadosYRecuentoTests`, `LotesYTrazabilidadTests` (lista,
  cuarentena, trazabilidad del proveedor al cliente pasando por una fabricación, devoluciones y permisos).
- **Interfaz**: `lib/lotes.test.ts`, `pages/lotes.test.tsx`, `pages/fichaLotes.test.tsx`, `clasica/lotesArticulo.test.ts`.

La baja de lo caducado, con su justificante, se hace con un [documento de almacén](inventario.md#documentos-de-almacén-al3).
