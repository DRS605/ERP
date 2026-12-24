# Devoluciones de clientes

Lo que un cliente trae de vuelta se apunta en su propio documento, la **devolución** (`DV2026/00001`), en **Ventas › Devoluciones** (`/devoluciones`). Dice qué vuelve, de qué albarán, factura o ticket salió, por
qué, a qué sitio del almacén va y con qué rectificativa se le ha abonado. Antes solo se podía rectificar la factura diciendo que la mercancía volvía, sin rastro de por qué, de qué lote ni de lo que está por llegar.

## Hacerla

Se busca por el **cliente** o por el **número del albarán, la factura o el ticket** que trae. También con el botón **Devolver** de la ficha del albarán y de la factura. En la caja se hace todo de una vez, con el dinero, desde **Últimas ventas** (`puesto-de-venta.md`). Sale lo que se ha llevado y aún puede
devolver, agrupado por documento, y se escribe cuánto vuelve de cada cosa. De cada línea se puede decir:

| Dato | Si no se dice |
|---|---|
| Lote | Si salió de uno solo, es ese. Si salió de varios, el último que salió |
| Qué se hace con ello | Lo que mande el motivo |
| Motivo | El de toda la devolución |

Una línea se parte si una parte es de otro lote o va a otro sitio. No se puede devolver más de lo que se entregó y no ha vuelto, ni lo que ya se le quitó con una rectificativa (`devolucion.excede`). Una
devolución es de un cliente, de un pagador y de una moneda.

- **Ya está aquí**: entra en el almacén en el momento.
- **Pendiente de recibir**: queda anunciada, con el transportista, la matrícula y los bultos. Se puede cambiar entera hasta que se **recibe**. Hasta entonces no mueve existencias ni se abona.

## Qué se hace con lo que vuelve

| | Dónde entra | ¿Se puede vender? |
|---|---|---|
| Vuelve a la venta | En su lote, en la ubicación de la que salió | Sí |
| Se aparta para revisarlo | En la ubicación de devoluciones del almacén. Si no tiene ninguna, se da de alta sola (`DEVOLUCIONES`) | No, hasta traspasarlo a otro sitio |
| No vuelve | No entra: se lo queda el cliente o se tira | — |

Un kit vuelve por sus componentes. El movimiento es `DevolucionVenta`, enlazado a la devolución.

## En qué queda

| Estado | Qué quiere decir |
|---|---|
| Por recibir | Anunciada |
| Por abonar | Ha llegado y algo de lo que lleva estaba facturado |
| Abonada | Se le ha hecho la rectificativa de todo |
| Descontada antes de facturar | No estaba facturado: se quita de lo que queda por facturar del albarán, y no hay nada que abonar |
| Cerrada sin abono | Se decidió no abonarla, y dice por qué (se le repone, no procede…). Se puede volver a abrir |
| Anulada | Se deshace: la mercancía sale otra vez y el albarán queda como estaba. No se puede si ya tiene un abono |

De una línea facturada en parte, primero se descuenta lo que no se había facturado. El albarán lo enseña en **Devuelto**; si vuelve entero sin facturar, queda en ese estado.

## Abonarla

**Abonar** enseña la rectificativa antes de emitirla. Se puede abonar solo una parte, y descontar unos **gastos** (el porte de vuelta) con su concepto. Sale por diferencias, con la clave R1 y la causa
«Devolución de mercancía» o «Devolución de envases y embalajes» según el motivo (LIVA, art. 80.Uno.1.º, y 80.Dos). Si sus facturas no se pueden corregir juntas, sale una por cada una.

- Se abona al precio y con los descuentos de su factura, también con lo que le toca del descuento de toda la factura. Los cargos aparte, como los portes, no se devuelven solos.
- La rectificativa **no vuelve a mover el almacén**: ya lo hizo la devolución. Lleva su número, y desde ella se llega a la devolución.
- Lo que falte por pagar de la factura baja en lo mismo, y lo demás queda a favor del cliente (ver `tesoreria.md`).
- Si se entró por una factura, se abona de esa antes que de otra.

Mientras algo está por abonar no se anula su factura (`factura.con_devolucion`) ni se hace a mano una rectificativa que devuelva lo mismo (`rectificativa.devolucion_pendiente`): se abonaría dos veces.

## Por una reclamación

Si el cliente reclamó y se le reconoció que lo devuelve, la devolución se abre desde la **reclamación** con lo que falta ya escrito, y al hacerla queda compensada (ver `reclamaciones-venta.md`). Si reclamó
que **no le llegó**, no entra nada en el almacén: solo se le quita de lo que paga.

## Los motivos

**Ventas › Motivos de devolución y reclamación** (`/motivos-incidencia`). Son del grupo y sirven para las devoluciones y las reclamaciones. Cada uno dice qué se hace con lo que vuelve, si son **envases** y si hay que
**explicar** qué ha pasado. La primera vez salen doce habituales. Los que están en algún documento no se borran: se dan de baja.

## Papel y correo

- **Justificante** sin importes, en el idioma del cliente, con el lote, el motivo y sitio para la firma. Se imprime y se envía a los correos de los albaranes.
- **Lista** en PDF o en hoja de cálculo, con los filtros de la pantalla.
- La **traza** entre documentos la enseña entre la factura y la rectificativa.

## En los demás módulos

| Dónde | Qué hace |
|---|---|
| Pedido | Lo devuelto sin facturar no vuelve a estar pendiente de servir |
| Contabilidad | Si se contabilizan los albaranes, se rehace el asiento del albarán con lo que queda. El abono, con la rectificativa |
| Impuesto del plástico | Lo devuelto sin facturar no lo lleva la factura; lo abonado, en la rectificativa |
| Cierre de periodo | Tipo `DevolucionVenta`: no se hace, recibe ni anula en un periodo cerrado |
| Series | Tipo `DevolucionVenta`, con la serie de la empresa o la del cliente. Por defecto, `DV` |

## API

| Método | Ruta | Qué hace |
|---|---|---|
| GET | `/devoluciones-venta` | La lista: `desde`, `hasta`, `clienteId`, `estado`, `motivoId`, `albaranId`, `facturaId`, `texto` |
| GET | `/devoluciones-venta/lista.pdf`, `/lista.csv` | La misma, para imprimir o para una hoja de cálculo |
| GET | `/devoluciones-venta/devolvible?clienteId=` (o `albaranId=`, `facturaId=`) | Lo que aún puede devolver |
| GET | `/devoluciones-venta/lotes?albaranId=` (o `facturaId=`) | Con qué lotes salió cada línea |
| POST | `/devoluciones-venta` | La hace |
| GET, PUT | `/devoluciones-venta/{id}` | La lee; cambia sus datos y, si no ha llegado, sus líneas |
| POST | `/devoluciones-venta/{id}/recibir`, `/cerrar`, `/reabrir`, `/anular` | Cambia su estado |
| POST | `/devoluciones-venta/{id}/abonar` (y `/prever`) | La rectificativa: `{ lineas, fechaEmision, serie, motivo, gastos, conceptoGastos }` |
| GET, POST | `/devoluciones-venta/{id}/pdf`, `/destinatarios`, `/enviar` | El justificante y su correo |
| GET, POST, PUT, DELETE | `/motivos-incidencia` | El maestro de motivos |

Leer pide `factura.leer`; lo demás, `factura.emitir`; la hoja de cálculo, `datos.exportar`.

## Persistencia y pruebas

- Migración `DevolucionesDeVenta`: `devolucion_venta`, con sus líneas y sus abonos, `motivo_incidencia`, lo devuelto y lo abonado en la línea del albarán y, en la línea de la factura, de qué línea de albarán sale. En las
  facturas de antes se rellena si solo puede ser una: mismo albarán, artículo, descripción y cantidad.
- Quien devuelve, abona, rectifica o anula reserva antes las facturas y los albaranes, siempre en el mismo orden: dos a la vez no devuelven dos veces lo mismo.
- `DevolucionVentaTests` (reglas), `DevolucionesVentaEndpointsTests` (de principio a fin, kits, tickets, envases, otra moneda, contabilidad, plástico, cierre, dos a la vez, permisos y aislamiento) y React
  `devoluciones-venta.test.tsx`.

## Lo que no hace

- Descontar lo devuelto en la **siguiente factura** en lugar de hacer una rectificativa, que la ley permite si todo lleva el mismo IVA (RD 1619/2012, art. 15.2). La rectificativa vale siempre.
- Una carta de porte para la mercancía que se recoge con un camión propio.
- Los cargos fijos de un albarán que vuelve entero sin facturar no se facturan.
