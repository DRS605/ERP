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
El ciclo de la remesa (presentar, anticipar, cobrar, devolver, anular, volver a descargar) y el fichero de devoluciones del banco (`pain.002`) están en `tesoreria.md`.

## Pagos a proveedores — Transferencias SEPA (pain.001 / Cuaderno 34.14)

Cada fichero sale de una **remesa de pagos** guardada (su ciclo, en `tesoreria.md`). El de transferencias es `pain.001.001.03` o, si la cuenta
de cargo lo indica en su ficha, `pain.001.001.09` (SEPA 2019), con el código `INST` cuando son inmediatas. Un `PmtInf` por día de cargo; la
referencia de cada transferencia (`EndToEndId`) identifica los rechazos que devuelve el banco, y el concepto lleva los números de factura del
proveedor.

- **Ordenante (cuenta de cargo, T6c2b).** El **banco propio elegido** (`cuentaBancariaId`, ha de ser
  una cuenta bancaria activa de la empresa; si no, 400 `pagos.cuenta_cargo_no_valida`) o, sin elegir,
  el IBAN de los datos de cobro de la empresa. Su banco (`DbtrAgt`) va con el BIC de la cuenta o, si no
  lo tiene escrito, el de la entidad de su IBAN; `NOTPROVIDED` si no se conoce. La respuesta trae
  `ibanCargo`.
- **Beneficiario.** La cuenta que fijan las **condiciones del proveedor en la empresa**
  (`CuentaBancariaSujetoId`) o, si no, su **cuenta predeterminada para pagos**; ambas son cuentas de su
  sujeto (ver «Cuentas bancarias del tercero» en `terceros.md`). `Cdtr/Nm` es el **titular** de la
  cuenta si se ha indicado y, si no, el nombre del proveedor; `CdtrAgt` lleva el **BIC** de la cuenta,
  o `NOTPROVIDED`.
- **Lo que queda fuera, con el motivo** (`omitidos`; si no queda ninguno, 400 `pagos.sin_pagos`):
  - los gastos **anulados** o **pendientes de aprobación** (solo se paga lo registrado) y los ya pagados;
  - los de proveedores con los **pagos bloqueados** (bloqueo `Pagos` o total, T6b);
  - los de proveedores que tienen fijado **otro banco propio** en sus condiciones
    (`CuentaBancariaEmpresaId`): «se le paga desde {banco}: va en una remesa de esa cuenta»;
  - los de proveedores sin cuenta, con IBAN inválido o con una cuenta fuera de la zona SEPA;
  - los que se pagan por otro medio, los que van en otra moneda y los que ya están en otra remesa;
  - los abonos que superan lo que se paga a ese proveedor.

`POST /tesoreria/remesas-pago` con `{ formato, vencimientos: [{ tipo, documentoId, numero }], fecha?, cuentaBancariaId?, agrupar, cargoUnico, inmediata, notas? }`.

### Qué se puede pagar — `GET /tesoreria/remesas-pago/vencimientos`

Un vencimiento por fila (`?formato=`, `?cuenta=` banco de cargo, `?hasta=`), con los abonos en negativo: documento y registro, proveedor,
vencimiento, pendiente, forma de pago, la cuenta a la que se le pagaría, `admitido` y, si no, su `motivo`; `bloqueado` si tiene los pagos
bloqueados, y la remesa en la que ya está. La interfaz clásica sigue leyendo `GET /tesoreria/pagos/pendientes`, por gasto.

## UI

En **Tesorería → Remesas de adeudos** (las dos UI):

- **Adeudos a clientes**: un vencimiento por fila, con formato (SEPA XML o Cuaderno 19), corte «Vencen
  hasta», «Cargo no antes de» y esquema (Automático, CORE o B2B). Cada fila enseña el **mandato** que se
  usará, su esquema, la secuencia que le toca y la cuenta de cargo. Los plazos que ya van en una remesa,
  los de otro esquema o cuyo cliente no está domiciliado salen marcados con el motivo y no se pueden
  elegir.
- **Remesas generadas**: lista con estado; el detalle (con el mandato y la secuencia de cada adeudo)
  permite descargar de nuevo el fichero, marcarla cobrada (con fecha de abono), anularla y devolver un
  adeudo con su motivo.
- **Remesas de pago** (React, en su propia pantalla): lista con filtros, remesa nueva con el formato, la cuenta de cargo y los vencimientos,
  y su ficha, desde la que se descarga el fichero, se presenta, se paga, se registran o importan los rechazos y se avisa a los proveedores.
  También se abre desde *Pagos*, con los vencimientos seleccionados («Incluir en una remesa»). En la clásica, «Transferencia SEPA» y
  «Confirming» guardan la remesa con el banco predeterminado y enumeran lo que quedó fuera y por qué.

El fichero se descarga para subirlo al banco. Las acciones en masa de *Facturas* y *Cobros* generan
también remesas guardadas (con todos los plazos pendientes de las facturas elegidas).

## Cobros — Cuaderno 19 clásico (CSB, texto de 162 posiciones)

`GenerarCuaderno19` produce el fichero heredado de ancho fijo (registro 5180 presentador y, por cada
fecha de cargo, 5170 ordenante, 5670 adeudos y 5870 total; 5980 total general, que cuenta todos los
registros salvo él mismo). Usa la misma selección por vencimiento que SEPA y también se guarda como
remesa; domicilia en la cuenta predeterminada para cobros del cliente. El **NIF + sufijo** del
presentador y del ordenante sale del identificador de acreedor (`ES97000B12345678` → `B12345678000`).
`POST /tesoreria/cuaderno19` con el mismo cuerpo (sin esquema).

## Pagos — Confirming

Cada cuenta bancaria indica el formato que admite su entidad (`formatoConfirming`) y el número de contrato (`contratoConfirming`). Deja fuera lo mismo que las transferencias salvo la falta de cuenta: el banco puede
pagar por cheque a un proveedor sin IBAN. Los datos obligatorios que falten en la ficha del proveedor (NIF, domicilio, código postal, población y correo) se avisan al generar la remesa.

**Estándar de la Asociación Española de Factoring** (`Aef`, el que se propone; versión de febrero de 2017). Texto ASCII con registros de 250 posiciones:

| Registro | Contenido |
|---|---|
| 1 | Ordenante: razón social, NIF, fecha de la remesa, contrato (sin él, el sufijo), IBAN de cargo, divisa EUR, confirming estándar, referencia y tipo «FU» |
| 2 | Domicilio del ordenante |
| 3, 4 y 5 | Un bloque por proveedor y cuenta: identificación y domicilio; correo de pagos; transferencia o cheque, IBAN, BIC y país de la cuenta si es de fuera |
| 6 | Uno por vencimiento: número de factura (con `/n` si tiene varios vencimientos), signo, importe, emisión, vencimiento y la referencia de la transferencia, que vuelve en el extracto |
| 7 | Proveedores e importe total |

**Cuaderno 68** (`Cuaderno68`). Las órdenes de pago a proveedores basadas en él que admite, entre otros, el Grupo Cajamar (marzo de 2016). Registros de 100 posiciones: 03 (ordenante), 06 (por pago: 010 a 013 beneficiario, 014 cabecera
del pago, 015 a 043 facturas, 044 cuenta de abono y 045 correo) y 08 (totales). El **número de pago** tiene siete cifras (cuatro del número de la remesa y tres del orden del pago) y una de control: el resto de dividir entre 7 el código
de identificación (9000 si el beneficiario es residente y 9100 si no) seguido del número. Caben 29 facturas por pago, lo que pasa de ahí va en otro, y 999 pagos por remesa.

> El Cuaderno 19 clásico es un formato heredado cuyas posiciones pueden variar por entidad. Conviene validar cualquiera de estos ficheros en el servicio de pruebas del banco antes de usarlo.

El helper `RegistroCsb` construye registros de ancho fijo (alfa a la izquierda, numérico a la
derecha; importes en céntimos; mayúsculas sin acentos y solo ASCII, con la Ñ como N, para que cada letra ocupe una posición).

## Tests

- **Unitarios**: `RemesaAdeudosTests` (validaciones al crear, cobrar, devolver, anular).
- **Integración**: `RemesaPorVencimientoTests` (10) — tres plazos en tres `PmtInf`, sin re-remesar
  por SEPA ni por C19, plazo suelto y después el resto, corte por fecha, anular libera, cobrar +
  devolver, cobro de remesa no borrable a mano, cobrar aparte lo que ya va en una (409), factura en remesa no
  anulable, motivo sin mandato, C19 guardado por bloques.
- **Integración**: `MandatosSepaEndpointsTests` — secuencia por mandato (FRST → RCUR dentro de una
  remesa y entre remesas, OOFF consumido), separación CORE/B2B, mandatos sin firma, caducados o de baja,
  modificaciones (`OrgnlMndtId`, `OrgnlDbtrAcct`, `SMNDA`), identificador de acreedor inválido y NIF +
  sufijo del C19.
- **Integración**: `PagosCondicionesTests` (6, T6c2b) — se paga a la cuenta de las condiciones desde el
  banco elegido (ordenante y BIC en el `pain.001`, cabecera del confirming), sin banco elegido el cargo es
  el IBAN de cobro, banco propio del proveedor (solo desde esa cuenta), pagos bloqueados y gastos
  anulados fuera, cuenta de cargo no válida (400), y la lista de pagables (primer plazo, `hasta`, sin
  cuenta = solo confirming, lo pagado ya no sale).
- **Unitarios**: `RemesaPagoTests` — agrupación, abonos, cargo único, cambios antes de presentarla, pago por días, rechazos y sus vueltas atrás.
- **Integración**: `RemesasDePagoEndpointsTests` — ciclo completo con sus asientos, aprobación, abonos, rechazos registrados y leídos del
  fichero, avisos por correo, permisos y lo que no se puede pagar aparte.
- **Unitarios**: `FicheroConfirmingTests` — los dos formatos, posición a posición, y el dígito de control del ejemplo de la norma.
- **Unitarios**: `CuentaCargoPagoTests` (3) — BIC escrito, deducido del IBAN o desconocido.
- **Integración**: la remesa de transferencias genera un `pain.001` con los proveedores con cuenta
  (con su BIC y el titular como beneficiario) y omite los que no la tienen; el Cuaderno 19 clásico produce registros de 162 posiciones (5180…5980);
  el confirming, los siete registros de 250 del estándar.
