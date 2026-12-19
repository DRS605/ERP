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
- Ambas usan `CarteraMultiplazo.PendientePorVencimiento`, que imputa lo cobrado FIFO y cae con elegancia a
  un único vencimiento (la `FechaVencimiento` + total) para facturas antiguas sin vencimientos guardados.
- **Remesas** (Tesorería): calculan el pendiente de cada plazo con `RepartoVencimientos`, que primero
  imputa a su propio plazo lo cobrado por remesa (un adeudo cobra un plazo concreto) y reparte FIFO el
  resto. Estos dos informes siguen repartiendo todo FIFO: si se cobra por remesa un plazo posterior
  antes que uno anterior, el total pendiente de la factura coincide, pero el informe atribuye lo
  pendiente al plazo más tardío. Pendiente de unificar cuando se aborde Tesorería.

## Pantalla

*Análisis de gestión* muestra, bajo la antigüedad de cartera, la tabla **«Cartera de cobro · vencimientos
(multiplazo)»** con cada plazo pendiente.

## Compatibilidad

- Las facturas anteriores a este cambio no tienen filas en `vencimiento_factura`; la cartera las trata
  como un único vencimiento por su total y `FechaVencimiento`, igual que antes.
- Tickets y rectificativas se emiten al contado (un vencimiento).

Migración: `VencimientosFactura` (tabla `vencimiento_factura`, en el esquema de Facturación).
