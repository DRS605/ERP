# Ciclo de venta (pedido y albarán)

Completa el lado de ventas al nivel del de compras: **presupuesto → pedido de venta → albarán de
entrega → factura**. Vive en el módulo **Facturación** y reutiliza toda la maquinaria de emisión de
facturas (numeración correlativa, VeriFactu, salida de existencias, vencimientos y contabilización).
Multiempresa (RLS sobre `pedido_venta` y `albaran_venta`).

## Pedido de venta

Segundo eslabón. Se crea directamente o **desde un presupuesto** (copia sus líneas), congela el
nombre del cliente y numera por empresa · ejercicio (con serie opcional resuelta por la numeración
avanzada, `TipoDocumento.PedidoVenta`).

Un presupuesto **se convierte una sola vez**: al crear el pedido queda `Aceptado` con su
`PedidoVentaId`, y ni se puede convertir en otro pedido ni facturar aparte (409
`presupuesto.no_borrador`). Si el pedido se **cancela sin haber facturado nada**, el presupuesto vuelve
a `Borrador` y se puede volver a convertir. Lo mismo al **anular la factura** que salió directamente de
un presupuesto.

Estados: `Borrador → Confirmado → Servido → Facturado`, más `Cancelado`.

- `Servido`: pedido en curso, con algo entregado o facturado pero no todo facturado.
- `Facturado`: todo el pedido está facturado.

Cada línea guarda la cantidad, el precio, el descuento y el código de IVA, y lleva el seguimiento de lo
**servido** y lo **facturado**. Se puede cancelar mientras no esté facturado entero.

## Albarán de entrega

Tercer eslabón. Documenta qué y cuánto se entrega al cliente contra un pedido confirmado; al crearse
actualiza las cantidades servidas del pedido (no se puede entregar más de lo pedido). El albarán es la
**salida real de existencias**: descuenta lo entregado del inventario y consume la reserva del pedido
(ver `inventario.md`). Numera por empresa · ejercicio (`TipoDocumento.AlbaranVenta`).

### Precios y estado (V1a1)

Cada línea del albarán guarda **su propio precio**, descuento e IVA (los del pedido al entregar), el coste
del artículo ese día y cuánto se ha facturado de ella. La factura lleva los precios del albarán, no los del
pedido.

| Estado | Qué significa |
|---|---|
| `PendienteValorar` («Sin precio») | Alguna línea no tiene precio. Hasta ponerlo no se factura. |
| `PendienteFacturar` («Sin facturar») | Con todos sus precios y nada facturado. |
| `FacturadoParcial` («Facturado en parte») | Se ha facturado una parte. |
| `Facturado` | Todo facturado. |
| `SinFactura` («Cerrado sin factura») | Lo que quedaba no se va a cobrar (muestra, reposición, regalo), con su motivo. Se puede volver a abrir. |
| `Anulado` | La mercancía volvió al almacén. Conserva su número. |

- **Cambiar** (`PUT /albaranes-venta/{id}`): la cabecera entera y el precio, el descuento y el IVA de lo que aún
  no se ha facturado. Las cantidades no: ya han salido del almacén. Los precios que la tarifa del cliente no deja
  tocar se rechazan igual que en el pedido.
- Si la empresa **contabiliza los albaranes**, cambiar un precio rehace el asiento: se revierte el anterior y se
  hace el nuevo con la fecha del día del cambio.
- **Anular**: solo lo que no se ha facturado y no va en una carta de porte emitida. La mercancía vuelve al almacén
  y al lote de donde salió, y lo entregado queda otra vez por servir en su pedido, reservado de nuevo.
- **Cerrar sin factura** pide el motivo. Si después se anula la factura de un albarán, el albarán se reabre solo.

### Facturar albaranes

`POST /albaranes-venta/facturar` hace **una factura con uno o varios albaranes del mismo cliente**, enteros o con
la cantidad que se diga de cada línea.

- Las líneas van agrupadas por albarán, y la factura guarda de cuál es cada una (`LineaFactura.AlbaranId`, número y
  fecha). El impreso y la pantalla dicen «Albarán X del dd/mm/aaaa».
- La cabecera de la factura es lo que los albaranes tienen en común; lo que no coincide lo pone la ficha del cliente.
- La fecha de operación es la de la última entrega. La factura no puede ser anterior a ella.
- Los cargos porcentuales de cada pedido van sobre lo que se factura de ese pedido. Los de importe fijo, una sola vez.
- La factura y lo que se anota en albaranes y pedidos se guardan juntos. Dos facturas a la vez del mismo albarán no
  lo duplican: la segunda responde 409.
- Una factura solo puede reunir entregas de un mismo mes natural (art. 13 del RD 1619/2012). Hoy la pantalla lo
  **avisa**; repartirlas sola en una factura por mes llega con la facturación en bloque (V1b).

### Impreso, correo y portal

- El albarán se imprime **sin precios**, salvo que la ficha del cliente diga «Quiere sus albaranes con precios»
  (`Cliente.AlbaranValorado`). En cada uno se puede pedir lo contrario: `GET /albaranes-venta/{id}/pdf?valorado=true|false`.
- Al enviarlo se eligen los emails del cliente, y se pueden escribir otros.
- El portal del cliente enseña el importe de los albaranes solo a quien los pide con precios.

### Pantalla

**Ventas › Albaranes** (`/albaranes`): lista con filtros (texto, estado, almacén y fechas; «Con algo por facturar»
junta todo lo pendiente), PDF y hoja de cálculo, y la factura de los que se marquen. Cada uno se abre en su ficha,
con lo que se entregó y sus lotes, el envío y las notas. Pedidos, facturas, cartas de porte, la situación y el riesgo
del cliente enlazan con él. `/facturas/{id}` y `/pedidos-venta/{id}` abren también el documento directamente.

El albarán no dice su almacén si al entregar no se elige: la mercancía sale de donde estuviera reservada. V1a2 lo
anotará siempre.

## Facturación del pedido

`POST /pedidos-venta/{id}/facturar` genera una **factura real** reutilizando `EmitirFactura` (con su
numeración fiscal, huella VeriFactu, vencimientos y contabilización). La factura lleva el recargo de
equivalencia si el cliente está en el régimen según su ficha (ver `facturacion.md`), también sobre los
cargos del pedido.

**Qué se factura:**

- **Con albaranes:** se factura **lo entregado y aún sin facturar** de todos sus albaranes, al precio de cada uno.
  La línea de factura lleva esa cantidad como `CantidadEntregada`, así que la factura no vuelve a sacar
  stock. Lo que falte por entregar se factura cuando se entregue, en otra factura.
- **Sin ningún albarán (venta directa):** se factura **todo el pedido**. La mercancía sale del almacén
  con la factura y las líneas quedan servidas.
- Si todo lo entregado ya está facturado, responde 409 `pedidoventa.nada_que_facturar` («Entrega con un
  albarán lo que falta para poder facturarlo»). También es 409 un pedido en borrador, cancelado o ya
  facturado entero.

Cada factura queda anotada en el pedido (tabla `facturacion_pedido_venta`: factura, línea, cantidad
facturada y la parte servida con la propia factura). `FacturaIds` las devuelve de la primera a la
última, y `FacturaId` es la última.

`HayQueFacturar` dice si el botón **Facturar** tiene algo que hacer. La UI lo usa para mostrarlo, con el
texto «Facturar lo entregado» cuando hay albaranes.

**Cargos del pedido:**

- Los **fijos** (portes, embalaje…) van **solo en la primera factura**; `FacturaCargosId` anota cuál fue.
- Los **porcentuales** van en cada factura, sobre su base.

Las reservas que queden vivas se liberan cuando ya no queda nada por servir.

**Anular** una factura de pedido (`POST /facturas/{id}/anular`) **libera el pedido**:

- Lo facturado vuelve a estar pendiente de facturar. Si la factura llevaba los cargos fijos, la
  siguiente los vuelve a llevar.
- Lo entregado con albarán sigue entregado; el albarán vuelve a estar por facturar.
- En una venta directa, la mercancía vuelve al almacén con la anulación, la línea vuelve a quedar
  pendiente de servir y el stock **se vuelve a reservar** para el pedido.
- El estado se recalcula (`Confirmado` / `Servido`).

Las facturas anuladas antes de este cambio se liberan al migrar (`FacturacionPorEntregasYPresupuestoUnico`).

## API

| Método | Ruta | Auth | Descripción |
|---|---|---|---|
| `GET` | `/pedidos-venta` | `factura.leer` | Lista los pedidos de venta. |
| `GET` | `/pedidos-venta/{id}` | `factura.leer` | Pedido con sus líneas. |
| `POST` | `/pedidos-venta` | `factura.emitir` | Crea un pedido de venta. **201** |
| `POST` | `/pedidos-venta/desde-presupuesto` | `factura.emitir` | Crea un pedido copiando un presupuesto. **201** |
| `POST` | `/pedidos-venta/{id}/confirmar` | `factura.emitir` | Confirma el pedido. |
| `POST` | `/pedidos-venta/{id}/cancelar` | `factura.emitir` | Cancela el pedido. |
| `POST` | `/pedidos-venta/{id}/entregar` | `factura.emitir` | Registra un albarán de entrega. |
| `GET` | `/pedidos-venta/{id}/albaranes` | `factura.leer` | Albaranes de entrega del pedido. |
| `POST` | `/pedidos-venta/{id}/facturar` | `factura.emitir` | Factura lo entregado sin facturar (o todo el pedido, si no hay albaranes). **201** |
| `GET` | `/albaranes-venta` | `factura.leer` | Lista. Filtros: `desde`, `hasta`, `clienteId`, `estado`, `pendientes`, `pedidoId`, `almacenId`, `comercialId`, `transportistaId`, `texto`. También `/lista.pdf` y `/lista.csv` (esta con `datos.exportar`). |
| `GET` | `/albaranes-venta/{id}` | `factura.leer` | Con sus totales, sus lotes, sus pedidos, facturas y cartas de porte. |
| `PUT` | `/albaranes-venta/{id}` | `factura.emitir` | Cambia la cabecera y los precios de lo no facturado. |
| `POST` | `/albaranes-venta/facturar` | `factura.emitir` | Una factura con uno o varios (`albaranIds`), enteros o por `lineas`. **201** |
| `POST` | `/albaranes-venta/{id}/cerrar` · `/reabrir` | `factura.emitir` | Lo cierra sin factura, con su motivo, o lo vuelve a abrir. |
| `POST` | `/albaranes-venta/{id}/anular` | `factura.emitir` | Lo anula, con su motivo. |

## Persistencia

- Esquema **`facturacion`**: tablas `pedido_venta` (+ `linea_pedido_venta`) y `albaran_venta`
  (+ `linea_albaran_venta`), con RLS por empresa en los cabeceros; las líneas se protegen a través de
  su padre (filtro global de EF Core).
- Índice único `(empresa_id, ejercicio, numero)` en `pedido_venta`.
- `facturacion_pedido_venta` (dependiente del pedido): una fila por línea y factura, con `orden`,
  `factura_id`, `linea_pedido_id`, `cantidad` y `cantidad_servida_con_factura`. Lleva el índice
  `ix_facturacion_pedido_venta_factura` para encontrar el pedido de una factura al anularla.
- `pedido_venta.factura_cargos_id` y `presupuesto.pedido_venta_id`.
- `linea_albaran_venta` lleva precio (nulo = por fijar), descuento, IVA, coste y lo facturado; `facturacion_albaran_venta`
  dice cuánto se llevó cada factura de cada línea; `linea_factura` guarda su albarán.
- Migración `AlbaranesConPrecioYEstado`: a los albaranes de antes les pone el precio de su pedido, reparte entre ellos lo
  ya facturado (del más antiguo al más reciente) y les da su estado.
- Migraciones anteriores: `CicloVenta` y `FacturacionPorEntregasYPresupuestoUnico`. Esta segunda, sobre los datos
  de antes:
  - libera los pedidos y presupuestos de facturas ya anuladas;
  - anota la factura vigente de cada pedido;
  - acepta los presupuestos que ya se habían convertido en pedido.

## Tests

- **Integración**
  - `VentasCicloEndpointsTests`:
    - el pedido calcula el total y arranca en borrador;
    - no se factura sin confirmar;
    - el albarán actualiza lo servido y no permite entregar de más;
    - facturar un pedido confirmado genera una factura real, la enlaza y no permite refacturar;
    - se puede crear un pedido a partir de un presupuesto.
  - `FacturacionPorEntregasTests`:
    - facturación parcial en varias facturas;
    - portes solo en la primera factura;
    - anular libera el pedido sin tocar el stock entregado;
    - venta directa anulada devuelve el stock y lo vuelve a reservar;
    - un presupuesto se convierte una sola vez y la cancelación lo reabre;
    - anular la factura de un presupuesto o de un proyecto los libera;
    - el relleno de la migración.
  - `AlbaranesVentaEndpointsTests`: factura de varios albaranes o de una parte, precio propio, cierre y reapertura, anulación
    con su mercancía y su reserva, asiento rehecho, lista e impresos, carta de porte, relleno de los antiguos y dos facturas a la vez.
- **Unitarios** (`FacturacionPedidoVentaTests`, `AlbaranVentaTests`): las mismas reglas sobre el dominio.
- **React** (`albaranes-venta.test.tsx`): lista, filtros, factura de varios y de una parte, ficha, motivos, impresión y envío.

## Futuro (documentado)

- V1a2: albarán directo o con líneas de varios pedidos y presupuestos, cambiar cantidades y elegir el lote.
- V1b: albaranar y facturar en bloque, criterio de facturación por cliente y una factura por mes natural.
- Totales de presupuesto y pedido con el recargo de equivalencia del cliente (el albarán y la factura ya lo llevan).
