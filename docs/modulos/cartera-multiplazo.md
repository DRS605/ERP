# Cartera multiplazo (vencimientos por factura)

Lleva los **plazos de pago múltiples** de la forma de pago hasta la **cartera de cobro**: una factura con
forma de pago a 30/60/90 ya no es un único saldo, sino **tres vencimientos** que se envejecen y se saldan
por separado.

## Modelo

- **`VencimientoFactura`** (entidad *owned* de `Factura`, tabla `vencimiento_factura`): número de orden,
  fecha e importe. Se generan **al emitir** la factura con el calculador de la forma de pago
  (`CalendarioVencimientos`, en Núcleo), repartiendo el total a partes iguales (el último plazo absorbe el
  redondeo, de modo que la suma cuadra con el total) y ajustando al día de pago fijo si lo hay.
- La factura mantiene su `FechaVencimiento` = fecha del **último** plazo (compatibilidad). Una factura al
  contado o sin plazos queda con **un** vencimiento por el total.
- **El modelo de cobros no cambia**: el cobro se sigue registrando como un `Movimiento` de Tesorería
  contra la factura entera. El reparto de lo cobrado entre los vencimientos se calcula **FIFO** (cubre
  antes los más antiguos) en los informes, no se persiste.

## Cartera de cobro

- **Aging** (`/informes/aging-cartera`): ahora clasifica por la fecha de **cada vencimiento** pendiente,
  no por una única fecha de la factura. Una factura a 90 días con el primer plazo vencido y el resto por
  vencer reparte su saldo entre los tramos correctos.
- **Cartera detallada** (`/informes/cartera-vencimientos`): lista cada plazo pendiente de cobro con su
  número (`2/3`), cliente, fecha, importe, pendiente, días vencido y tramo. Es la cartera multiplazo:
  una factura a 30/60/90 aparece como tres líneas que se van saldando por orden.
- Las dos dan aparte lo que los clientes tienen **a favor** (`aFavor`): facturas cobradas de más tras rectificarlas. No se
  resta de lo pendiente (ver «Lo que el cliente tiene a favor» en [Tesorería](tesoreria.md)).
- Ambas usan `CarteraMultiplazo.PendientePorVencimiento`, que imputa lo cobrado FIFO y cae con elegancia a
  un único vencimiento (la `FechaVencimiento` + total) para facturas antiguas sin vencimientos guardados.
- **Remesas** (Tesorería): calculan el pendiente de cada plazo con `RepartoVencimientos`, que primero
  imputa a su propio plazo lo cobrado por remesa (un adeudo cobra un plazo concreto) y reparte FIFO el
  resto. Estos dos informes siguen repartiendo todo FIFO: si se cobra por remesa un plazo posterior
  antes que uno anterior, el total pendiente de la factura coincide, pero el informe atribuye lo
  pendiente al plazo más tardío. Pendiente de unificar cuando se aborde Tesorería.

## Cartera de pago (T6c2a)

Los gastos tienen ya sus propios plazos (ver [Gastos · Vencimientos](gastos.md#vencimientos-t6c2a)), así
que la cartera de **pago** funciona igual que la de cobro:

- **`GET /informes/cartera-pagos`** (`informe.leer`), con `?proveedorId=` opcional, lista cada plazo
  pendiente de los gastos **registrados**: gasto, concepto, nº de la factura del proveedor, proveedor,
  fecha del gasto, plazo (`2/3`), vencimiento, importe, pendiente, días vencido y tramo. Trae
  `totalPendiente` y `totalVencido`. Los anulados y los pendientes de aprobación no salen.
- Lo pagado se reparte por orden de vencimiento (`GastoDto.PendientePorVencimiento`).
- **Previsión de tesorería** (`/tesoreria/proyeccion`): las facturas y los gastos entran **plazo a
  plazo**, cada uno en la semana o el mes de su vencimiento. Antes la factura entraba entera en su último
  vencimiento y el gasto entero en su fecha. Los gastos anulados ya no salen como pagos pendientes (antes
  sí), ni los pendientes de aprobación.
- **Conciliación bancaria**: un gasto anulado o pendiente de aprobación ya no se propone para casar un
  cargo. **Riesgo del proveedor**: el gasto anulado deja de sumar.

## Pantalla

*Análisis de gestión* muestra, bajo la antigüedad de cartera, la tabla **«Cartera de cobro · vencimientos
(multiplazo)»** con cada plazo pendiente.

**Pagos · cartera** (React, `/pagos`) es la cartera de pago: una fila por plazo pendiente (vence,
proveedor, concepto con su nº de factura, plazo, situación y pendiente), con el pendiente y lo vencido
arriba; pulsar un plazo registra su pago con el pendiente de ese plazo. La pestaña **«Pagos a
proveedores»** de Remesas agrupa los plazos por gasto (se paga el gasto entero) y lo ordena por su primer
vencimiento, con «N de M plazos». Las dos leen la cartera en una sola petición (antes pedían el saldo de
cada gasto).

## Compatibilidad

- Las facturas anteriores a este cambio no tienen filas en `vencimiento_factura`; la cartera las trata
  como un único vencimiento por su total y `FechaVencimiento`, igual que antes.
- Tickets y rectificativas se emiten al contado (un vencimiento).

Migración: `VencimientosFactura` (tabla `vencimiento_factura`, en el esquema de Facturación).
