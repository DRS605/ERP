# Ficheros bancarios (remesas de cobro y pago)

Generación de ficheros para el banco desde Tesorería. Estado actual:

## Cobros a clientes — Adeudos SEPA (pain.008 / Norma 19.14)

`GenerarRemesaSepa` produce el fichero `pain.008.001.02` de adeudos directos a partir de los **mandatos
SEPA** de los clientes (ver «Mandatos SEPA» en `terceros.md`):

- **Esquema** de la remesa: `CORE` (cualquier deudor) o `B2B` (empresas, sin reembolso). Vacío es
  automático: B2B si todos los adeudos tienen mandato B2B y, si no, CORE. Los adeudos del otro esquema
  quedan fuera con el motivo (los bancos reciben CORE y B2B en ficheros distintos).
- **Secuencia por adeudo**, según el uso de su mandato: `OOFF` (pago único), `FRST` (primer adeudo del
  mandato, o primero tras cambiar de banco) y `RCUR` (los siguientes). Un `PmtInf` por fecha de cargo y
  secuencia.
- **Mandato** (`MndtRltdInf`): referencia y fecha de firma; si cambió después de presentarse,
  `AmdmntInd=true` con la referencia anterior (`OrgnlMndtId`), la cuenta anterior del mismo banco
  (`OrgnlDbtrAcct`) o `SMNDA` si cambió de banco.
- **Deudor**: el titular de la cuenta del mandato (o el cliente) y su BIC (`NOTPROVIDED` si no se
  conoce).

Requiere IBAN e **identificador de acreedor válido** de la empresa y, por cliente, un mandato vigente.
Va **por vencimiento**: un adeudo por plazo pendiente, cargado en su fecha, y la remesa queda
**guardada** (con el mandato, el IBAN y la secuencia de cada adeudo) para que un plazo no se remese dos
veces. Omite (informando) lo no domiciliable o ya remesado.
`POST /tesoreria/remesa` con `{ vencimientos? | facturaIds? | carteraIds?, vencimientoHasta?, fechaCobro?, esquema? }`.
El ciclo de la remesa (cobrar, devolver un adeudo, anular, volver a descargar) está en `tesoreria.md`.

## Pagos a proveedores — Transferencias SEPA (pain.001 / Cuaderno 34.14)

`GenerarTransferenciasSepa` produce el fichero `pain.001.001.03` de transferencias para pagar el
pendiente de los gastos indicados. Requiere IBAN de la empresa (ordenante) y la cuenta del proveedor
(beneficiario): su **cuenta predeterminada para pagos**, que es una cuenta de su sujeto (ver «Cuentas
bancarias del tercero» en `terceros.md`). El beneficiario (`Cdtr/Nm`) es el **titular** de la cuenta si
se ha indicado y, si no, el nombre del proveedor; su banco (`CdtrAgt`) va con el **BIC** de la cuenta, o
`NOTPROVIDED` si no se conoce. Omite, con el motivo, los gastos ya pagados y los de proveedores sin
cuenta, con IBAN inválido o con una cuenta fuera de la zona SEPA.
`POST /tesoreria/transferencias` con `{ gastoIds, fechaPago? }`.

## UI

En **Tesorería → Remesas SEPA** (las dos UI):

- **Adeudos a clientes**: un vencimiento por fila, con formato (SEPA XML o Cuaderno 19), corte «Vencen
  hasta», «Cargo no antes de» y esquema (Automático, CORE o B2B). Cada fila enseña el **mandato** que se
  usará, su esquema, la secuencia que le toca y la cuenta de cargo. Los plazos que ya van en una remesa,
  los de otro esquema o cuyo cliente no está domiciliado salen marcados con el motivo y no se pueden
  elegir.
- **Remesas generadas**: lista con estado; el detalle (con el mandato y la secuencia de cada adeudo)
  permite descargar de nuevo el fichero, marcarla cobrada (con fecha de abono), anularla y devolver un
  adeudo con su motivo.
- **Pagos a proveedores**: transferencias SEPA y confirming.

El fichero se descarga para subirlo al banco. Las acciones en masa de *Facturas* y *Cobros* generan
también remesas guardadas (con todos los plazos pendientes de las facturas elegidas).

## Cobros — Cuaderno 19 clásico (CSB, texto de 162 posiciones)

`GenerarCuaderno19` produce el fichero heredado de ancho fijo (registro 5180 presentador y, por cada
fecha de cargo, 5170 ordenante, 5670 adeudos y 5870 total; 5980 total general, que cuenta todos los
registros salvo él mismo). Usa la misma selección por vencimiento que SEPA y también se guarda como
remesa; domicilia en la cuenta predeterminada para cobros del cliente. El **NIF + sufijo** del
presentador y del ordenante sale del identificador de acreedor (`ES97000B12345678` → `B12345678000`).
`POST /tesoreria/cuaderno19` con el mismo cuerpo (sin esquema).

## Pagos — Confirming (Cuaderno 68, texto de 100 posiciones)

`GenerarConfirming` produce el fichero de confirming (cabecera 01, detalle 02 por proveedor/factura,
totales 09) para que el banco gestione el pago a proveedores. `POST /tesoreria/confirming` con
`{ gastoIds }`. No exige IBAN del proveedor (el banco gestiona la adhesión), pero incluye su cuenta
predeterminada para pagos si la tiene, con el titular de la cuenta como beneficiario.

> **Aviso**: el Cuaderno 19 clásico y el Confirming (C68) son formatos heredados de ancho fijo cuyos
> offsets pueden variar por entidad. Están implementados como **mejor esfuerzo** con la estructura
> estándar AEB y **deben validarse contra el servicio de pruebas del banco** antes de producción
> (mismo criterio que los ficheros oficiales AEAT). Para la mayoría de bancos el formato vigente es el
> **SEPA XML** (pain.008 / pain.001), que sí se genera con precisión.

El helper `RegistroCsb` construye registros de ancho fijo (alfa a la izquierda, numérico a la
derecha; importes en céntimos; mayúsculas sin acentos conservando la Ñ).

## Tests

- **Unitarios**: `RemesaAdeudosTests` (validaciones al crear, cobrar, devolver, anular).
- **Integración**: `RemesaPorVencimientoTests` (10) — tres plazos en tres `PmtInf`, sin re-remesar
  por SEPA ni por C19, plazo suelto y después el resto, corte por fecha, anular libera, cobrar +
  devolver, cobro de remesa no borrable a mano, cobrar tras un cobro manual (409), factura en remesa no
  anulable, motivo sin mandato, C19 guardado por bloques.
- **Integración**: `MandatosSepaEndpointsTests` — secuencia por mandato (FRST → RCUR dentro de una
  remesa y entre remesas, OOFF consumido), separación CORE/B2B, mandatos sin firma, caducados o de baja,
  modificaciones (`OrgnlMndtId`, `OrgnlDbtrAcct`, `SMNDA`), identificador de acreedor inválido y NIF +
  sufijo del C19.
- **Integración**: la remesa de transferencias genera un `pain.001` con los proveedores con cuenta
  (con su BIC y el titular como beneficiario) y omite los que no la tienen; el Cuaderno 19 clásico produce registros de 162 posiciones (5180…5980);
  el Confirming produce cabecera 01 + detalle + totales 09 de 100 posiciones.
