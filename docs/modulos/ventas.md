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

## Facturación del pedido

`POST /pedidos-venta/{id}/facturar` genera una **factura real** reutilizando `EmitirFactura` (con su
numeración fiscal, huella VeriFactu, vencimientos y contabilización). La factura lleva el recargo de
equivalencia si el cliente está en el régimen según su ficha (ver `facturacion.md`), también sobre los
cargos del pedido.

**Qué se factura:**

- **Con albaranes:** se factura **lo entregado y aún sin facturar**, línea a línea (servido − facturado).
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
- Lo entregado con albarán sigue entregado; el albarán no se deshace.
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

## Persistencia

- Esquema **`facturacion`**: tablas `pedido_venta` (+ `linea_pedido_venta`) y `albaran_venta`
  (+ `linea_albaran_venta`), con RLS por empresa en los cabeceros; las líneas se protegen a través de
  su padre (filtro global de EF Core).
- Índice único `(empresa_id, ejercicio, numero)` en `pedido_venta`.
- `facturacion_pedido_venta` (dependiente del pedido): una fila por línea y factura, con `orden`,
  `factura_id`, `linea_pedido_id`, `cantidad` y `cantidad_servida_con_factura`. Lleva el índice
  `ix_facturacion_pedido_venta_factura` para encontrar el pedido de una factura al anularla.
- `pedido_venta.factura_cargos_id` y `presupuesto.pedido_venta_id`.
- Migraciones: `CicloVenta` y `FacturacionPorEntregasYPresupuestoUnico`. Esta segunda, sobre los datos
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
- **Unitarios** (`FacturacionPedidoVentaTests`): las mismas reglas sobre el dominio.

## Futuro (documentado)

Elegir en pantalla qué líneas y cantidades facturar (hoy se factura todo lo entregado pendiente).
Totales de presupuesto, pedido y albarán con el recargo de equivalencia del cliente (hoy solo lo calcula
la factura).
