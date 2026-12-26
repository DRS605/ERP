# Devoluciones a proveedores (C5b)

La mercancía que se devuelve a un proveedor se registra en su propio documento, la **devolución** (`DP2026/00001`), en **Compras › Devoluciones** (`/devoluciones-compra`). Recoge qué se devuelve, de qué
albarán de compra procede, la causa, el lote, el nº de autorización del proveedor (RMA) y cómo se compensa: con un **abono** o con la **reposición** de la mercancía.

## Alta

Desde **Nueva devolución**, eligiendo el proveedor, o con el botón **Devolver** de la ficha del albarán y **Devolver mercancía** de la ficha de la factura. Se muestran los albaranes del proveedor con lo recibido,
lo ya devuelto, las existencias y el precio, y se indica la cantidad de cada línea.

- **Límite**: lo recibido menos lo ya devuelto, contando las devoluciones preparadas (`devolucion_compra.cantidad_superada`).
- **Lotes**: los del albarán. Si solo hay uno, se toma sin indicarlo; si hay varios, se propone primero el que queda en el almacén. Se puede devolver un lote bloqueado.
- **Mercancía sin albarán registrado**: se añade el artículo con su cantidad y su precio; sin precio, el del proveedor.
- **Precio**: el de la línea del albarán con sus conceptos en el precio y sus descuentos. No se cambia.
- Una devolución es de un solo proveedor y de una sola moneda, al cambio del albarán.
- Causa, almacén y lotes pueden ser distintos en cada línea.

Una devolución **pendiente de salida** no mueve existencias y se puede cambiar entera. Con la **salida** se descuenta la mercancía del almacén, con su lote y a su coste de entrada; no se admite sin existencias
(`devolucion_compra.sin_existencias`). Después solo cambian la causa, los datos de transporte y las notas.

## Estados

| Estado | En pantalla | Significado |
|---|---|---|
| `Preparada` | Pendiente de salida | Registrada, sin salir del almacén. |
| `PorAbonar` | Pendiente de abono | Ha salido y falta la rectificativa del proveedor. |
| `PorReponer` | Pendiente de reposición | Ha salido y falta la mercancía que la sustituye. |
| `Abonada` | Abonada | La rectificativa cubre todo lo devuelto. |
| `Repuesta` | Repuesta | Se ha recibido la reposición completa. |
| `Descontada` | Sin facturar | No estaba facturada: se descuenta de lo pendiente de facturar del albarán y no hay abono. |
| `Cerrada` | Cerrada sin compensar | Se cierra con su motivo. Se puede volver a abrir. |
| `Anulada` | Anulada | La mercancía vuelve al almacén y el albarán queda como estaba. No se admite con abonos o reposiciones. |

De una línea facturada en parte se descuenta primero lo que no se había facturado. Si el proveedor factura el albarán completo a pesar de la devolución, lo descontado pasa a estar pendiente de abono.
Mientras no haya abonos ni reposiciones, la compensación se puede cambiar de abono a reposición y al contrario.

## Abono

**Registrar abono** abre una factura rectificativa de compra, por diferencias y con la causa «Devolución de mercancía» («Devolución de envases» si esa es la causa de la devolución), con las líneas de la
devolución en negativo al precio de su factura. Falta indicar el número y la fecha de la factura del proveedor. Ver [rectificativas recibidas](gastos.md#facturas-rectificativas-del-proveedor-c5a).

- Un abono puede cubrir varias devoluciones del mismo proveedor y moneda: se seleccionan en la lista y se registra el abono conjunto. También puede cubrir solo una parte.
- **Vincular una rectificativa registrada** relaciona la devolución con una que ya estaba. Se puede desvincular.
- La línea de la rectificativa guarda la de la devolución (`lineaDevolucionId`). Sin proveedor en la petición, se toma el de la factura que rectifica.
- Al anular o corregir la rectificativa, la devolución vuelve a estar pendiente de abono en lo que corresponda.
- Lo pendiente de abono se muestra al precio del albarán; el importe definitivo es el de la rectificativa.
- La rectificativa no mueve existencias ni cambia el coste de entrada: ya lo hizo la devolución.

## Reposición

**Recibir reposición** registra el albarán de compra de la mercancía que sustituye a la devuelta: completa o en parte, con sus lotes. Ese albarán no se factura; entra al coste de lo que sustituye y enlaza con la
devolución. Al anularlo, la devolución vuelve a estar pendiente de reposición.

## Impreso y correo

Impreso configurable en **Diseño de impresos** (`DevolucionCompra`: proveedor, serie, empresa o estándar), en el idioma del proveedor. Cita el albarán del proveedor, la autorización, los lotes, la causa y el
transporte. Lleva importes si la compensación es un abono; se puede pedir con precios o sin ellos. Se envía a los correos de albaranes del proveedor. Hasta 300 devoluciones en un solo PDF.

## Efecto en otros módulos

| Dónde | Qué hace |
|---|---|
| Albarán de compra | Muestra lo devuelto por línea y sus devoluciones. Devuelto por completo sin facturar, queda **Devuelto**. Con devoluciones no se anula ni cambia su mercancía; sí sus precios. |
| Pedido | La devolución no reabre la recepción. Lo devuelto sin facturar deja de estar pendiente de facturar. |
| Inventario | Movimiento `DevolucionCompra`, con su documento de origen. También en la trazabilidad del lote. |
| Contabilidad | Si se contabilizan los albaranes, se renueva el asiento del albarán con lo que queda, con fecha del día. Lo pendiente de abono no tiene asiento hasta la rectificativa. |
| Impuesto del plástico | Lo devuelto a un proveedor de otro Estado de la UE cuenta como enviado fuera de España en el 592 y el A22. |
| Cierre de periodo | Tipo `DevolucionCompra`. Las pendientes de abono figuran en la revisión previa al cierre. |
| Series | Tipo `DevolucionCompra`. Prefijo `DP` por defecto. |

## API

Lectura con `compra.leer` y cambios con `compra.gestionar`; el abono, con `gasto.leer` y `gasto.gestionar`.

| Método | Ruta | Uso |
|---|---|---|
| `GET` | `/compras/devoluciones` | Lista: `desde`, `hasta`, `proveedorId`, `estado`, `pendientes`, `texto`. |
| `GET` | `/compras/devoluciones/por-devolver` | Mercancía recibida: `proveedorId`, `albaran` (repetible), `facturaId`, `texto` y `devolucionId` (la que se está cambiando). |
| `GET` | `/compras/devoluciones/{id}` | Ficha. |
| `POST` | `/compras/devoluciones` | Alta; con `enviar`, también la salida, en la fecha de la devolución. **201** |
| `PUT` | `/compras/devoluciones/{id}` | Cambio. Sin `lineas`, se conservan. |
| `POST` | `/compras/devoluciones/{id}/salida` | Salida del almacén (`fecha`; hoy si no se indica). |
| `POST` | `/compras/devoluciones/{id}/anular`, `/cerrar` | Con `motivo`. |
| `POST` | `/compras/devoluciones/{id}/reabrir` | Vuelve a quedar pendiente. |
| `POST` | `/compras/devoluciones/{id}/compensacion` | `Abono` o `Reposicion`. |
| `POST` | `/compras/devoluciones/{id}/reposicion` | Albarán de la reposición; sin `lineas`, todo lo pendiente. **201** |
| `GET` | `/compras/devoluciones/{id}/abono` | Rectificativa propuesta. |
| `POST`, `DELETE` | `/compras/devoluciones/{id}/abonos`, `/abonos/{facturaId}` | Vincula o desvincula una rectificativa. |
| `GET` | `/compras/devoluciones/{id}/pdf` | Impreso: `valorado`, `idioma` y `diseno`. |
| `POST` | `/compras/devoluciones/impresion` | Varias en un PDF (`ids`, `valorado`, `diseno`). |
| `GET`, `POST` | `/compras/devoluciones/{id}/destinatarios`, `/enviar` | Correo al proveedor. |

## Persistencia y pruebas

- Migraciones `DevolucionesAProveedor` (Compras: `devolucion_compra`, sus líneas, abonos y reposiciones, y lo devuelto en la línea del albarán) y `SerieDeDevolucionesAProveedor` (Organización).
- Toda operación reserva antes el turno de compras de la empresa: dos a la vez no devuelven dos veces lo mismo.
- `DevolucionCompraTests` (reglas), `DevolucionesCompraEndpointsTests` (lotes, facturado y sin facturar, abonos, reposición, sin albarán, contabilidad, cierre, permisos y aislamiento),
  `ImpresoDevolucionCompraTests`, `Modelo592EndpointsTests` y, en React, `devoluciones-compra.test.tsx`.

## Límites

- El envío por correo no queda anotado en el documento.
- Los conceptos aparte de importe fijo de un albarán devuelto por completo no se proponen para facturar.
