# Módulo Tesorería

Registro de **cobros** (contra facturas) y **pagos** (contra gastos), totales o parciales, y cálculo
del **saldo** de cada documento.

## Reglas (invariantes)

- **P1 — Sin sobrepago**: la suma de movimientos de un documento no puede superar su total. El caso
  de uso lo comprueba antes de registrar (devuelve 409). Sí puede quedar por encima si la factura baja después de
  cobrada: lo que sobra es del cliente (ver «Lo que el cliente tiene a favor»).
- **P2 — Estado derivado**: el estado (`Pendiente` / `Parcial` / `Liquidado`) se **calcula** a partir
  del total y de lo liquidado, nunca se fija a mano.
- **P3 — Solo se cobra la factura vigente**: una factura anulada no se debe y una rectificada se cobra
  en su rectificativa, así que ninguna de las dos admite cobros (409 `factura.no_cobrable`) ni entra en
  la remesa SEPA ni en el Cuaderno 19 (se omiten con su motivo). Al rectificarla entera, los cobros de la
  original **pasan a la rectificativa**. Si solo se corrige lo que cambia, la original se sigue cobrando y el abono se descuenta de lo que falte.
- **P4 — Un cobro o pago se puede deshacer**: `DELETE /tesoreria/movimientos/{id}` lo borra y el saldo
  del documento se recalcula solo (P2). Es el paso previo para anular una factura cobrada. El cobro de
  una **remesa** no se borra así (409 `movimiento.de_remesa`): se devuelve el adeudo desde la remesa.
- **P5 — Un vencimiento, una remesa viva**: un plazo de cobro solo puede ir en una remesa a la vez
  (comprobado al generarla y, además, con un índice único parcial en la base de datos). Vuelve a quedar
  libre si se anula la remesa o se devuelve su adeudo.
- **P6 — Una factura en otra moneda se debe en la suya** (V2d2c): lo que manda es lo que paga el cliente en su moneda;
  los euros que entran en el banco pueden ser más o menos de los que valía, y eso es la diferencia de cambio (ver
  «Cobros en otra moneda»).
- **Banco y BIC de las cuentas propias** (T7e1): al crear una cuenta bancaria de la empresa o cambiarle el
  IBAN, el banco y el BIC que no se escriban se toman del maestro de entidades bancarias del grupo (ver
  «Entidades bancarias» en `terceros.md`); una entidad de baja no se propone. La remesa y los pagos usan el BIC
  guardado en la cuenta; solo si no lo tiene lo buscan en la lista estándar.

## Cobros y pagos (TS2)

Cada vez que entra o sale dinero se registra una **operación** (`OperacionTesoreria`) con su número: un cobro (`CB2026/000001`), un pago (`PG2026/000001`), o un traspaso entre cuentas o un
movimiento directo del banco (`MT2026/00001`, un mismo contador). Los `movimiento` siguen siendo lo que salda cada documento; la operación es el apunte del banco que los junta.

- **Partidas.** Un cobro o un pago salda hasta 500 vencimientos, de uno o de varios terceros. Se dice de qué plazo es (`vencimiento`) o, sin decirlo, salda los que vencen antes. Los abonos se incluyen en
  negativo y se descuentan en el mismo cobro. Con otra moneda, `importeDivisa` manda y los euros son los del banco.
- **Conceptos.** Comisión, intereses, descuento por pronto pago, importe no recuperado, retención, impuestos… (`ConceptosDeOperacion`), cada uno con su cuenta del plan oficial, que se puede cambiar. A cargo de la
  empresa bajan lo que entra en un cobro y suben lo que sale en un pago.
- **Por dónde pasa el dinero.** La cuenta que se indica; si no, la caja abierta en efectivo, la cuenta del documento (la de cobro de la factura o la del proveedor en las condiciones de la empresa) o la
  predeterminada. La tarjeta de una caja va a la cuenta predeterminada.
- **Corregir** cambia la cuenta, el medio, la referencia o las notas, y rehace el asiento si cambia la cuenta. Lo que salda no se corrige: se **anula**, con su motivo, y se registra de nuevo. Una operación anulada
  conserva su número y lo que saldaba. La de una remesa deshace esa liquidación. La de una caja cerrada no se anula (`movimiento.caja_cerrada`).
- **Asiento** (con la contabilidad completa y «Contabilizar tesorería»): banco o caja contra el cliente o el proveedor, una línea por documento, más los conceptos y las diferencias de cambio (768/668). **Todo lo de
  una caja va en un solo asiento, el de su cierre**: cobros, pagos, entradas y salidas, diferencias (659/759) y lo retirado. Al anular, se revierte en su fecha.
- **Saldo de la cuenta bancaria**: su saldo inicial más las operaciones posteriores (`saldoCalculado`), y su extracto en `/tesoreria/cuentas-bancarias/{id}/movimientos`.
- **Permisos.** `cobro.registrar` para los cobros; `pago.registrar` para los pagos, los traspasos y los movimientos directos (403 `tesoreria.sin_permiso`). Con `informe.leer` se consulta todo sin registrar ni
  corregir nada.
- **Justificante** en PDF de cada operación (`ImpresoOperacion`), con lo que salda, sus gastos y, si está anulada, su motivo.
- **Cierre de periodo**: los tres tipos (`Cobro`, `Pago`, `MovimientoTesoreria`) se pueden cerrar hasta un día.
- **Lo anterior a la actualización** se numera por fecha con origen `Anterior`, sin cuenta y sin asiento. «Contabilizar tesorería» queda desactivado en las empresas que ya existían y activado en las nuevas.

La **cartera** (`/tesoreria/cartera?sentido=Cobro|Pago`) da los vencimientos pendientes, uno por línea, y los saldos a favor en negativo, para seleccionarlos juntos.

**Pantallas.** «Cobros» y «Pagos» enseñan los vencimientos pendientes y, en «Registrados», las operaciones. Con uno o varios seleccionados se registra el cobro o el pago (`NuevaOperacion`), con sus gastos en otra
pestaña, y se abre su ficha (`FichaOperacion`): documentos, conceptos, asiento, justificante, corrección y anulación. «Movimientos de tesorería» lista todas y da de alta traspasos y movimientos directos. La ficha
de la cuenta bancaria tiene su extracto. Los diálogos de cobrar o pagar desde una factura preguntan la cuenta o la caja (`CampoLugar`) y proponen la del documento.

`UnidadDeTrabajoTesoreria` lo hace en un sitio: al guardar, da operación a los movimientos que no la tienen (`/cobros`, `/pagos`, el mostrador, las remesas), quita de la suya los que se borran y manda a
Contabilidad lo que cambia. Los turnos se piden siempre en este orden: caja → documentos (por id) → serie.

## API

| Método | Ruta | Auth | Descripción |
|---|---|---|---|
| `GET` | `/tesoreria/cartera?sentido=&tercero=&hasta=&texto=` | según el sentido | Vencimientos pendientes y saldos a favor. |
| `GET` · `POST` | `/tesoreria/operaciones` | según el tipo | Lista (tipo, fechas, cuenta, caja, tercero, texto, estado, origen) y registra un cobro, un pago, un traspaso o un movimiento directo. **201** |
| `GET` | `/tesoreria/operaciones/conceptos` | cobros o pagos | Los conceptos con su cuenta contable. |
| `GET` · `PUT` | `/tesoreria/operaciones/{id}` | según el tipo | La operación y su corrección. |
| `POST` | `/tesoreria/operaciones/{id}/anular` | según el tipo | `{ motivo }`. |
| `GET` | `/tesoreria/operaciones/{id}/asiento` | según el tipo | Su asiento o el del cierre de su caja. |
| `GET` | `/tesoreria/operaciones/{id}/pdf` | según el tipo | Su justificante. |
| `GET` | `/tesoreria/cuentas-bancarias/{id}/movimientos?desde=&hasta=` | `empresa.ajustes` o `pago.registrar` | Extracto con el saldo después de cada movimiento. |
| `POST` | `/cobros` | permiso `cobro.registrar` | Registra un cobro de una factura. Si va en otra moneda, `importeDivisa` es lo que ha pagado e `importe`, los euros que han entrado (0 = al cambio del día). |
| `POST` | `/pagos` | permiso `pago.registrar` | Registra un pago de un gasto. |
| `DELETE` | `/tesoreria/movimientos/{id}` | permiso `cobro.registrar` o `pago.registrar`, según lo que sea | Deshace un cobro o un pago. 409 `movimiento.de_operacion` si se registró junto con otros: se anula la operación entera. Si es un descuento entre facturas, en las dos. **204** |
| `POST` | `/facturas/{id}/devolver` | permiso `cobro.registrar` | Apunta el dinero que se devuelve al cliente: `{ importe, fecha?, metodo?, importeDivisa? }`. 409 si es más de lo que tiene a favor o no tiene nada. **204** |
| `GET` | `/facturas/{id}/compensables` | permiso `factura.leer` | De qué facturas del mismo cliente y moneda se puede descontar, y lo que hay en cada una. |
| `POST` | `/facturas/{id}/compensar` | permiso `cobro.registrar` | Descuenta de unas facturas lo que hay a favor en otra: `{ facturas: [{ facturaId, importe }], fecha? }`. **204** |
| `GET` | `/facturas/{id}/saldo` | permiso `factura.leer` | Total, liquidado, pendiente y estado. |
| `GET` | `/facturas/{id}/cobro` | permiso `factura.leer` | Lo que falta de cada vencimiento, en qué remesa va y los cobros. |
| `GET` | `/tesoreria/diferencias-cambio?desde=&hasta=` | permiso `factura.leer` | Los cobros con diferencia de cambio de un periodo, con su cuenta, lo ganado y lo perdido (V2d2c). |
| `GET` | `/gastos/{id}/saldo` | permiso `gasto.leer` | Total, liquidado, pendiente y estado. |
| `GET` · `POST` | `/tesoreria/cuentas-bancarias` | permiso `empresa.ajustes` | Las cuentas de la empresa y dar de alta una. |
| `GET` · `PUT` · `DELETE` | `/tesoreria/cuentas-bancarias/{id}` | permiso `empresa.ajustes` | La ficha, con el saldo contable. Eliminar: 409 `cuenta.en_uso` si se ha usado. |
| `POST` | `/tesoreria/cuentas-bancarias/{id}/baja` · `/reactivar` · `/predeterminada` | permiso `empresa.ajustes` | Su estado. |
| `GET` | `/tesoreria/pagos/pendientes?cuenta=&hasta=` | permiso `pago.registrar` | Gastos que se pueden pagar desde un banco de cargo: primer plazo, cuenta del proveedor y motivo de lo que no (T6c2b; ver `ficheros-bancarios.md`). |
| `POST` | `/tesoreria/transferencias` · `/tesoreria/confirming` | permiso `pago.registrar` | Atajo de la interfaz clásica: guarda una remesa de pagos con los gastos indicados y devuelve su fichero. |
| `GET` · `POST` | `/tesoreria/remesas-pago` | leer: `pago.registrar` o `informe.leer`; generar: `pago.registrar` | Las remesas de pagos (`?desde&hasta&cuenta&texto`) y generar una (`{ formato, vencimientos, fecha?, cuentaBancariaId?, agrupar, cargoUnico, inmediata, notas? }`). |
| `GET` | `/tesoreria/remesas-pago/vencimientos` | permiso `pago.registrar` | Vencimientos y abonos de proveedores (`?formato=Transferencia\|Confirming&cuenta&hasta`): si se pueden remesar desde esa cuenta, con el motivo de los que no. |
| `GET` · `PUT` | `/tesoreria/remesas-pago/{id}` | leer o `pago.registrar` | Detalle, y cambiar la fecha de ejecución, el cargo, las transferencias inmediatas y las notas. |
| `GET` | `/tesoreria/remesas-pago/{id}/fichero` · `/pdf` | `pago.registrar` · leer | El fichero del banco (409 si espera aprobación) y la remesa impresa. |
| `POST` | `/tesoreria/remesas-pago/{id}/presentar` · `/quitar` · `/anular` | permiso `pago.registrar` | Presentarla (o deshacerlo), quitarle pagos y anularla. |
| `GET` · `POST` | `/tesoreria/remesas-pago/{id}/propuesta` · `/pagar` | permiso `pago.registrar` | Comisiones según las condiciones de la cuenta y registrar el pago (`{ fecha?, hasta?, gastos? }`; sin fecha, cada uno en su día de cargo). |
| `POST` | `/tesoreria/remesas-pago/rechazos` · `/rechazos/leer` | permiso `pago.registrar` | Registrar los pagos que rechaza el banco, y leerlos de su fichero (`pain.002`). |
| `GET` · `POST` | `/tesoreria/remesas-pago/{id}/avisos` (`/pdf`) | permiso `pago.registrar` | A quién se avisa de cada transferencia, el aviso impreso y enviarlos por correo. |
| `POST` | `/tesoreria/conciliacion` | permiso `cobro.registrar` | Lee un extracto Norma 43 y propone casaciones. |
| `POST` | `/tesoreria/remesa` | permiso `cobro.registrar` | Genera y guarda una remesa de adeudos SEPA (pain.008 / Norma 19), un adeudo por vencimiento. |
| `POST` | `/tesoreria/cuaderno19` | permiso `cobro.registrar` | Igual, en Cuaderno 19 clásico (CSB). |
| `GET` | `/tesoreria/remesas/vencimientos` | permiso `cobro.registrar` | Vencimientos de cobro pendientes (`?hasta=`, `?formato=SepaXml\|Cuaderno19`): si se pueden domiciliar y en qué remesa van. |
| `GET` | `/tesoreria/remesas` | permiso `cobro.registrar` o `informe.leer` | Remesas de la más reciente a la más antigua (`?desde&hasta&cuenta&texto`). |
| `GET` | `/tesoreria/remesas/{id}` | permiso `cobro.registrar` o `informe.leer` | Detalle con sus adeudos, sus liquidaciones y las facturas del banco. |
| `GET` | `/tesoreria/remesas/{id}/fichero` | permiso `cobro.registrar` | El fichero tal como se generó (para volver a descargarlo). |
| `PUT` | `/tesoreria/remesas/{id}` | permiso `cobro.registrar` | Modalidad (`Cobro`\|`Descuento`, antes de tener movimientos) y notas. |
| `GET` | `/tesoreria/remesas/{id}/pdf` | permiso `cobro.registrar` o `informe.leer` | La remesa impresa: adeudos, liquidaciones y devoluciones. |
| `POST` | `/tesoreria/remesas/{id}/presentar` | permiso `cobro.registrar` | `{ fecha?, quitar? }`: la marca presentada, o lo deshace. |
| `POST` | `/tesoreria/remesas/{id}/quitar` | permiso `cobro.registrar` | Quita adeudos (`{ adeudos }`) antes de presentarla y rehace el fichero SEPA. |
| `GET` | `/tesoreria/remesas/{id}/propuesta` | permiso `cobro.registrar` | `?tipo=Anticipo\|Cobro&fecha=`: nominal, intereses, comisiones e IVA según las condiciones de la cuenta. |
| `POST` | `/tesoreria/remesas/{id}/anticipar` | permiso `cobro.registrar` | El anticipo del banco (`{ fecha?, intereses, comisiones }`). |
| `POST` | `/tesoreria/remesas/{id}/cobrar` | permiso `cobro.registrar` | Cobra los adeudos (`{ fecha?, hasta?, gastos? }`; sin fecha, cada uno en su día de cargo). |
| `POST` | `/tesoreria/remesas/{id}/anular` | permiso `cobro.registrar` | Anula una remesa aún no cobrada y libera sus vencimientos (`{ motivo? }`). |
| `POST` | `/tesoreria/remesas/{id}/lineas/{lineaId}/devolver` | permiso `cobro.registrar` | Devuelve un adeudo, sin gastos (`{ motivo? }`). |
| `POST` | `/tesoreria/remesas/{id}/lineas/{lineaId}/restituir` | permiso `cobro.registrar` | Deshace la devolución de un adeudo que no se había cobrado. |
| `POST` | `/tesoreria/remesas/devoluciones` | permiso `cobro.registrar` | Devuelve varios adeudos, de una o varias remesas, con su código, sus gastos y la factura del banco. |
| `POST` | `/tesoreria/remesas/devoluciones/leer` | permiso `cobro.registrar` | Lee el fichero de devoluciones del banco (`pain.002`) sin registrar nada. |
| `GET` | `/tesoreria/remesas/motivos-devolucion` | permiso `cobro.registrar` | Los códigos SEPA con su nombre. |
| `GET` | `/tesoreria/previsiones` | permiso `factura.leer` | Lista los ingresos/gastos previstos. |
| `POST` | `/tesoreria/previsiones` | permiso `cobro.registrar` | Añade un ingreso o gasto previsto. **201** |
| `DELETE` | `/tesoreria/previsiones/{id}` | permiso `cobro.registrar` | Elimina una previsión. **204** |

## Cobros en otra moneda (V2d2c)

Una factura de 36,30 USD a 1 € = 1,20 USD son 30,25 € en los libros. Si el cliente paga los 36,30 USD y el banco abona
31 €, la factura queda **cobrada del todo** y los 0,75 € de más son una **diferencia de cambio**. Al registrar el
cobro se escriben las dos cosas: lo que ha pagado, en su moneda, y los euros que han entrado, que se proponen al cambio
del día.

Cada `Movimiento` guarda:

| Campo | Qué es |
|---|---|
| `Importe` | Los euros de la factura que salda. Es lo que siguen sumando el saldo, la cartera, el riesgo y los informes |
| `Divisa`, `ImporteDivisa` | Lo que ha pagado el cliente |
| `DiferenciaCambio` | Lo que ha entrado de más (ganancia, **768**) o de menos (pérdida, **668**) |
| `ImporteBanco` | `Importe + DiferenciaCambio`: lo que ha entrado. Es lo que cuentan el cierre de caja y el saldo inicial de la proyección |

- **Qué euros salda** (`DeudaEnDivisa`): se reparte por vencimientos, del más antiguo al último. El que se paga entero
  salda justo sus euros; uno a medias, los que le tocan, y le queda al menos un céntimo. Así, cuando se ha pagado todo
  en su moneda, en euros también queda a cero.
- **Sin decir los euros** (`importe: 0`) van al cambio del día del cobro; si no lo hay, 400 `divisa.sin_tasa`. **Sin
  decir lo pagado**, los euros se pasan al cambio de la factura y no hay diferencia.
- No se cobra más de lo que se debe en su moneda (409 `movimiento.sobrepago`). Una factura en euros no admite
  `importeDivisa` (400 `movimiento.no_divisa`). Dos cobros a la vez de la misma factura esperan turno.
- **Se ve lo que falta en su moneda** en la ficha de la factura, la lista, la cartera de cobros y el portal del cliente.
- **Tesorería › Diferencias de cambio** (`/diferencias-cambio`) da las de un periodo, lo ganado, lo perdido y la cuenta
  de cada una. Hoy un cobro no genera asiento, tampoco en euros, así que la diferencia tampoco se contabiliza sola: el
  informe da el dato para hacerlo.
- Las comisiones que descuenta el banco en una transferencia de fuera no se separan: cuentan como diferencia de cambio.

### Pagos en otra moneda (C4d)

Una factura de compra en divisa se paga igual: `POST /pagos` admite `importeDivisa`, reparte por vencimientos, propone los euros del día y guarda la diferencia. Al pagar se **gana**
cuando salen menos euros de los que valía la factura (`Movimiento.ResultadoCambio`). El informe de diferencias de cambio reúne cobros y pagos. Lo pendiente en su moneda se ve en la
ficha de la factura, en la lista de pagos y en la cartera. Las transferencias SEPA y el confirming solo van en euros: una factura en otra moneda se paga a mano.

## Lo que el cliente tiene a favor (V3b)

Una factura cobrada que luego se rectifica a menos se queda con más cobrado de lo que vale: esa diferencia es del
cliente. Su saldo sale en negativo y su situación es **A favor del cliente**. Hay dos formas de saldarlo, y las dos
admiten hacerlo por partes:

- **Devolverle el dinero** (`POST /facturas/{id}/devolver`). Es un cobro en negativo de esa factura, con su fecha y su
  método: resta en el cierre de caja, en el saldo de partida de la proyección y en lo cobrado del periodo.
- **Descontarlo de otras facturas** que tenga por pagar (`POST /facturas/{id}/compensar`), de una o de varias a la vez.
  Vale en los dos sentidos: desde la que está a favor o desde la que falta por pagar.

Descontar no mueve dinero. Son **dos movimientos unidos** por `CompensacionId`, uno en negativo en la factura que está a
favor y otro igual en positivo en la otra, con el método «Compensación»; no salen en el cierre de caja. Al deshacer uno
se deshacen los dos.

- Solo entre facturas del **mismo cliente** y de la **misma moneda** (409 `compensacion.otro_cliente` y
  `compensacion.otra_divisa`). No se descuenta más de lo que hay a favor ni de lo que falta por pagar en cada una (409
  `compensacion.excesiva` y `movimiento.sobrepago`). Si algo falla no se apunta nada.
- Lo que ya va en una **remesa** sin cobrar no se ofrece ni se puede descontar (409 `factura.en_remesa`).
- En **otra moneda** se devuelve o se descuenta en la suya. Si las dos facturas tenían cambios distintos, los euros no
  son los mismos: la diferencia de cambio se apunta en la que está a favor y sale en su informe.
- Varias personas a la vez, también con las mismas facturas cruzadas, esperan turno.
- Una factura con dinero apuntado, aunque sea devuelto, no se anula hasta deshacerlo.

Se hace desde la pestaña *Vencimientos y cobros* de la factura o desde **Tesorería › Cobros**, que lleva una segunda
lista con las facturas en las que se le debe dinero a un cliente. Esas facturas no se restan de lo pendiente: van aparte
en la cartera, en la antigüedad y en el portal del cliente, que lo ve como «A su favor». La previsión las cuenta como dinero que sale.

## Lo que debe un proveedor (C5a)

Lo mismo, al otro lado: una rectificativa del proveedor se descuenta sola de lo que falte por pagar en las facturas que corrige, y lo que sobre, porque ya estaban pagadas, queda **a favor de la empresa**.

- **Descontarlo de otras facturas** suyas (`POST /compras/facturas/{id}/compensar`), en los dos sentidos y con las mismas reglas: mismo proveedor, misma moneda, nada que vaya en una remesa y nunca más de lo que hay.
- **Registrar su reembolso** (`POST /compras/facturas/{id}/reembolso`): es un pago en negativo, que entra en el banco o en la caja.

Al anular la rectificativa se deshacen sus descuentos; si el proveedor ya ha devuelto el dinero, antes hay que deshacer el reembolso. **Tesorería › Pagos** lleva una segunda lista con estos saldos, que no se restan
de lo pendiente (`aFavor` y `totalAFavor` en `/informes/cartera-pagos`); la previsión los cuenta como dinero que entra. El motor es el mismo para los dos lados (`SaldosDeTercero`).

## Previsión de tesorería

`PrevisionTesoreria` es un **ingreso o gasto previsto** (aún no facturado ni documentado) que el
usuario añade a mano: `{ sentido (Ingreso/Gasto), concepto, importe (>0), fecha }`. No mueve saldos
reales; solo proyecta. La UI monta una **malla de previsión** que combina los vencimientos reales
(cobros de facturas y pagos de gastos pendientes) con estas previsiones, ordena por fecha, acumula un
**saldo proyectado** y distingue las previsiones a simple vista (se eliminan con un clic). RLS por
empresa (migración `PrevisionTesoreria`).

## Flujo de caja proyectado

`GET /tesoreria/proyeccion?saldoInicial=&semanas=` calcula en servidor el **flujo de caja proyectado**
semana a semana (`ProyeccionTesoreriaDto`). Consolida todos los vencimientos previstos: facturas
emitidas pendientes de cobro y gastos registrados pendientes de pago, **plazo a plazo** (cada vencimiento
en su tramo, con lo cobrado o pagado saldando primero los que vencen antes; T6c2a), cartera inicial viva,
cuotas de préstamos y leasing, y las previsiones manuales. Agrupa por semana (más un tramo «Vencido»
para lo atrasado), parte de un **saldo de partida** (el indicado, o por defecto el neto cobrado −
pagado) y acumula el **saldo proyectado**, devolviendo además el **saldo mínimo** y la fecha en que se
alcanza (detección de **descubierto**). El cálculo usa una única consulta por lote del liquidado por
documento, en lugar de N consultas. En la interfaz es el panel «Flujo de caja proyectado» (saldo de
partida editable; tramos en rojo cuando el saldo previsto es negativo).

**Horizonte y granularidad**: el parámetro `granularidad` elige el tipo de tramo — `Semanal` (por
defecto) o `Mensual` — y `periodos` (alias de `semanas`, que se mantiene por compatibilidad) indica
cuántos tramos: de 1 a **26 semanas** o de 1 a **18 meses** (12 por defecto en ambos). La vista semanal
sirve para el corto plazo operativo; la **mensual** agrupa por mes natural (el mes en curso arranca en
la fecha de hoy) y permite planificar el **año**. La interfaz ofrece un selector «12 semanas / 12 meses»
que conmuta entre ambas sin perder el saldo de partida ni el escenario elegido.

**Escenarios**: los parámetros `retrasoCobros` (días, 0–120) y `tasaImpago` (%, 0–100) permiten simular
escenarios aplicando sobre los **cobros** (no los pagos) un retraso y un recorte por impago. La interfaz
ofrece tres presets: Realista (0, 0 %), Prudente (+15 días, 5 %) y Pesimista (+30 días, 10 %), para ver
cómo se agrava el descubierto si los clientes pagan tarde y parte no cobra.

## Cuentas bancarias (TS1)

El maestro de cuentas de la empresa (`/cuentas-bancarias`, a página completa). Cada una lleva:

| Pestaña | Datos |
|---|---|
| Datos | Código (único; sin escribirlo, el siguiente), alias, tipo (**cuenta corriente** o **póliza de crédito**), IBAN (único y con sus dígitos de control), BIC y entidad; **cuenta contable**; saldo inicial y su fecha; identificador de acreedor SEPA y sufijo del ordenante propios de esa cuenta; observaciones |
| Condiciones | Lo pactado con la entidad: gestión de cobro (comisión por efecto, mínimo y gasto fijo por remesa), descuento (límite de la línea, interés, días mínimos, comisión y mínimo), devoluciones, transferencias e IVA de las comisiones; en una póliza, su límite, vencimiento, interés y comisión de no disponibilidad. Lo no pactado queda vacío y no se propone |
| Contacto | La entidad como acreedor (con ella se registran las facturas de sus comisiones), oficina, gestor, teléfono y email |

- **Cuenta contable**: sin escribirla se da de alta la siguiente libre (`57200001`…; una póliza, `52010001`…) en el plan de la empresa, con el
  alias. Dos cuentas no comparten subcuenta. En las dadas de alta antes de esta versión se asigna al guardarlas o al usarlas en un asiento.
  Las cajas del mostrador llevan la suya igual (`57000001`…). Puerto: `IPlanCuentasTesoreria`, que implementa Contabilidad.
- **Saldos**: el **del banco** es el último que se conoce (escrito o del extracto) y el **contable**, el de su subcuenta hoy (solo con
  contabilidad completa). Al actualizar de versión, el saldo inicial es el último del banco, con su fecha. Mientras no
  se actualice, el saldo del banco es el inicial.
- **Baja**: una cuenta con remesas, facturas que se cobran en ella o terceros que la tienen como banco propio no se elimina
  (`cuenta.en_uso`); se da de baja y deja de ofrecerse. La predeterminada no se da de baja mientras haya otra activa.
- `PUT /tesoreria/cuentas-bancarias/{id}` admite solo lo que cambia.

## Posición de tesorería consolidada

Cada cuenta bancaria guarda un **saldo actual** (`CuentaBancaria.SaldoActual`), que el usuario fija con
`PUT /tesoreria/cuentas-bancarias/{id}/saldo` (o se puede actualizar desde el saldo final de un extracto
Norma 43). `GET /tesoreria/posicion` devuelve la **posición consolidada** (`PosicionTesoreriaDto`): el
saldo total, el desglose por banco y el detalle por cuenta. Ese total es, además, el **saldo de partida
por defecto** del flujo de caja proyectado (cuando no se indica uno explícito y la empresa tiene cuentas
bancarias). Columnas `saldo_actual` y `saldo_actualizado_en` (migración `SaldoCuentaBancaria`).

## Conciliación bancaria (Norma 43)

`POST /tesoreria/conciliacion` recibe el contenido de un extracto bancario en formato **Norma 43**
(Cuaderno 43 / AEB43, el estándar que exportan los bancos españoles) y lo interpreta con
`ParserNorma43`: registros de 80 caracteres, importes de 14 dígitos con 2 decimales implícitos y
fechas `AAMMDD`. Para cada apunte propone una **casación automática**:

- **Abono** (haber, importe positivo) → la **factura emitida** cuyo importe **pendiente** coincide o, si no la hay, la factura en la que un
  proveedor debe justo eso.
- **Cargo** (debe, importe negativo) → el **gasto** cuyo importe pendiente coincide o, si no lo hay, la factura en la
  que un cliente tiene justo eso a favor.

La casación es solo una sugerencia (por importe exacto, sin reutilizar un documento para dos
apuntes). Cada sugerencia lleva `tipo`:

- `"Cobro"`: `documentoId` es una factura.
- `"Pago"`: `documentoId` es un gasto.
- `"Devolucion"`: `documentoId` es la factura en la que el cliente tenía dinero a favor.
- `"Reembolso"`: `documentoId` es la factura de compra con saldo a favor de la empresa.

El usuario la confirma registrando el movimiento con los endpoints habituales: `/cobros` con
`facturaId`, `/pagos` con `gastoId`, `/facturas/{id}/devolver` o `/compras/facturas/{id}/reembolso`. En todos el importe va en positivo. Las dos UI se guían
por ese `tipo`. No se persiste el extracto: es una ayuda de conciliación, no un libro contable.

## Remesas de adeudos (SEPA Norma 19 y Cuaderno 19)

Una remesa cobra por **domiciliación** los **vencimientos** pendientes de facturas y de la cartera
inicial. Requiere:

- En la **empresa** (Organización): IBAN de ingreso e **identificador de acreedor** SEPA
  (Ajustes → Datos de cobro).
- En cada **cliente** (Terceros), para SEPA, un **mandato vigente** en la empresa (firmado, no caducado,
  en una cuenta del sujeto con IBAN válido de la zona SEPA; ver «Mandatos SEPA» en `terceros.md`); para
  el Cuaderno 19, su cuenta predeterminada para **cobros**.

**Selección.** `POST /tesoreria/remesa` (o `/tesoreria/cuaderno19`) acepta:

- `vencimientos: [{ tipo, documentoId, numero }]`: los plazos exactos (lo que envían las dos UI);
- `facturaIds` / `carteraIds`: todos los plazos pendientes de esos documentos;
- `vencimientoHasta`: solo los plazos que vencen hasta esa fecha;
- `fechaCobro`: el cargo no se pide antes de esa fecha (por defecto, hoy + 3 días en SEPA y hoy en C19);
- `esquema` (`CORE`/`B2B`), solo SEPA. Vacío es *automático*: B2B si todos los adeudos elegidos tienen
  mandato B2B y, si no, CORE (los B2B quedan fuera con el motivo: van en otra remesa). Una remesa es de
  un solo esquema porque los bancos los reciben en ficheros distintos.
- `secuencia`: ya no hace falta. Cada adeudo lleva la de su mandato (`OOFF`, `FRST` o `RCUR`); si se
  envía, solo se guarda como dato de la remesa.

**Un adeudo por vencimiento.** Una factura a 30/60/90 da tres adeudos, cada uno por lo que queda de su
plazo y cargado en `max(vencimiento, fechaCobro)`. El fichero lleva un bloque por fecha de cargo
(`PmtInf` en SEPA, uno por fecha de cargo **y secuencia**; 5170/5670/5870 en C19) y el `EndToEndId` es
«referencia-n» cuando hay varios plazos.

**Mandato de cada adeudo (SEPA).** Se elige el mandato vigente en la fecha de cargo y del esquema de la
remesa (el de la cuenta predeterminada para cobros y, si no, el firmado más reciente). El deudor es el
titular de su cuenta, con su BIC. Si un mandato entra varias veces en la remesa, el primer cargo lleva
su secuencia (`FRST` si nunca se ha usado) y los siguientes `RCUR`; un mandato de pago único solo admite
un adeudo. Si el mandato cambió de referencia o de cuenta después de presentarse, el primer adeudo lleva
la **modificación** (`AmdmntInd` con `OrgnlMndtId`, `OrgnlDbtrAcct` o `SMNDA`; ver `terceros.md`).
Lo pendiente de cada plazo se calcula con `RepartoVencimientos`: lo cobrado por remesa se imputa a su
propio plazo y el resto de cobros se reparte FIFO.

**Fuera de la remesa** (con su motivo, en `omitidas`/`omitidos`): documento ya cobrado, plazo que ya va
en otra remesa viva («ya está en la remesa nº N»), plazo que vence después del corte, plazo
inexistente; en SEPA, cliente sin mandato o con el mandato pendiente de firma, caducado, de baja, ya
usado (pago único), sin cuenta utilizable o de otro esquema; en C19, cliente sin cuenta o con IBAN
inválido; factura cuya **forma de pago** se cobra por otro medio (transferencia, confirming, efectivo…:
«se cobra por transferencia (forma de pago «X»), no con recibo domiciliado.», ver
[formas de pago](formas-pago.md)). Si no queda ningún adeudo, 409.

**Pagos por medio** (T7a): las transferencias SEPA solo pagan gastos cuyo medio (el de su forma de pago o
el habitual del proveedor) es transferencia o sin indicar; el confirming, confirming o sin indicar; un gasto
por recibo domiciliado, pagaré, efectivo, tarjeta, cheque o compensación no sale en ningún fichero.

**Remesa guardada** (`RemesaAdeudos`, numerada por empresa). Guarda formato, esquema, secuencia (la
única de sus adeudos o `VARIAS`), el fichero generado y una línea por adeudo (documento, plazo, cliente,
vencimiento, cargo, importe, identificador y, en SEPA, el mandato con su referencia, el IBAN cargado y
la secuencia). De esas líneas sale el uso de cada mandato (`IConsultaUsoMandatos`). Su ciclo:

| Situación | Cómo se llega | Qué supone |
|---|---|---|
| Preparada | al generar el fichero | Bloquea sus vencimientos (P5) y la anulación de sus facturas (`factura.en_remesa`). Se le pueden quitar adeudos (`quitar`): el fichero SEPA se rehace; el Cuaderno 19 se genera de nuevo. |
| Presentada | `presentar`, con su fecha | Ya no se le quitan adeudos. Se deshace mientras no tenga movimientos. |
| Anticipada | `anticipar`, solo al descuento | El banco abona el importe menos intereses y comisiones, y se le debe hasta que cobra los adeudos. |
| Cobrada en parte / Cobrada | `cobrar`, hasta un día de cargo | Una operación de cobro por cada día de cargo, que es como abona el banco, con un movimiento por adeudo. Si algún documento ya no tiene ese pendiente, 409 y no se cobra nada. |
| Devuelta | todos sus adeudos devueltos | — |
| Anulada | `anular`, sin anticipo ni cobros | Libera todos sus vencimientos. |

**Modalidad.** *Al cobro*: el dinero entra cuando se cargan los adeudos. *Al descuento*: primero el anticipo y después el cobro, que cancela la deuda con el banco (5208) sin que entre dinero. El riesgo de
descuento de cada cuenta (anticipado y no cobrado, `riesgoDescuento`) se compara con el límite pactado y avisa si lo supera, sin impedirlo.

**Comisiones e intereses.** `GET /tesoreria/remesas/{id}/propuesta` los calcula con las condiciones de la cuenta (comisión por adeudo con su mínimo y gasto por remesa; interés por los días que faltan, con sus
días mínimos). Se pueden cambiar. **Con IVA son una factura del banco**: se registra como factura de compra de su acreedor (el de la ficha de la cuenta), con su número, y queda pagada en la misma cuenta. Sin IVA van
a la 626 en el propio asiento.

**Devolución.** Una o varias a la vez (`POST /tesoreria/remesas/devoluciones`), con su código SEPA (AM04, MD01…), su motivo y sus gastos. El cobro no se borra: la devolución es **otra operación**, en negativo y con
su fecha, y el plazo vuelve a estar pendiente. De un adeudo que aún no se había cobrado no se mueve dinero; si se había anticipado, se devuelve al banco. Los gastos se pueden **reclamar al cliente**: quedan en su
cartera, sin IVA por ser una indemnización (430 contra 759). La cartera dice cuántas veces se ha devuelto un vencimiento, cuándo y por qué. Los códigos de cuenta o mandato (`revisarMandato`) avisan de revisarlo.

**Fichero de devoluciones.** `POST /tesoreria/remesas/devoluciones/leer` lee el estado de adeudos del banco (`pain.002`), encuentra cada adeudo por la referencia de su remesa y su identificador y propone fecha, motivo
y gastos. Lo que no se identifica se enumera con su incidencia y no se registra.

| Asiento | Debe | Haber |
|---|---|---|
| Cobro (al cobro) | 572, 626 | 430 de cada cliente |
| Anticipo | 572, 665, 626 | 5208 |
| Cobro de lo anticipado | 5208 | 430 de cada cliente |
| Devolución | 430 de cada cliente, 626 | 572 |
| Gastos reclamados | 430 | 759 |

Una remesa sin cuenta elegida se abona en el IBAN de los datos de cobro y queda ligada a la cuenta bancaria de la empresa que lo tenga. La operación de una remesa se anula desde su ficha mientras no haya otra
posterior que dependa de ella, y con ella se deshace esa liquidación.

## Remesas de pagos (transferencias SEPA y confirming)

Una remesa de pagos (`RemesaPago`, numerada por empresa, aparte de las de adeudos) paga a la vez **vencimientos** de facturas de compra y de la cartera inicial desde una cuenta de la empresa. Solo en euros. Qué entra y por
qué no lo demás está en `ficheros-bancarios.md`.

**Agrupación.** Con *agrupar por proveedor* sale una transferencia por proveedor, cuenta y día, que puede descontar sus **abonos**; un abono sin facturas del mismo proveedor que lo cubran no entra. Sin agrupar, una por vencimiento.
**Cargo único** (un apunte en el banco por día) o uno por transferencia. Las transferencias pueden ser **inmediatas**.

| Situación | Cómo se llega | Qué supone |
|---|---|---|
| Pendiente de aprobación | al generarla, si una regla de `RemesaPago` alcanza su total | El fichero no se descarga ni se presenta. Rechazada, queda anulada y sus vencimientos, libres. Si al aprobarla ha pasado la fecha de ejecución, pasa al siguiente día hábil. |
| Preparada | al generarla o aprobarla | Sus vencimientos no se pagan por otra vía (409 `movimiento.en_remesa`), ni sus facturas se anulan, corrigen o compensan. Se le pueden quitar pagos y cambiar la fecha: el fichero se rehace. |
| Presentada | `presentar`, con su fecha | Ya no cambia. Se deshace mientras no tenga movimientos. |
| Pagada en parte / Pagada | `pagar`, hasta un día de cargo | Una operación de pago por cada día de cargo, con un movimiento por vencimiento. |
| Rechazada | todas sus transferencias rechazadas | — |
| Anulada | `anular`, sin pagos registrados | Libera todos sus vencimientos. |

**Confirming.** Cada cuenta bancaria dice qué formato admite su entidad y el número de contrato: el **estándar de la Asociación Española de Factoring** (registros de 250 posiciones; el que se propone) o el basado en el **Cuaderno 68**
(registros de 100, con su número de pago y dígito de control). El detalle de cada fichero está en `ficheros-bancarios.md`. El banco trata con el proveedor, así que el fichero lleva su NIF, su domicilio y su correo de pagos: si falta alguno
obligatorio se avisa al generarla.

**Rechazos.** El banco rechaza transferencias enteras, con su código SEPA (AC04, AM04…). El pago no se borra: el rechazo es otra operación, en negativo y con su fecha, y las facturas vuelven a estar pendientes. Si la transferencia
no había salido de la cuenta, solo se anota. Los códigos de cuenta avisan de revisar la del proveedor. Las comisiones, en el pago y en el rechazo, siguen las mismas reglas que en las remesas de adeudos.

**Aviso al proveedor.** Presentada o pagada, cada proveedor recibe por correo (a sus direcciones con uso «Pagos») el detalle de su transferencia en su idioma, con el PDF. Queda anotado cuándo se le avisó.

| Asiento | Debe | Haber |
|---|---|---|
| Pago | 400 de cada proveedor, 626 | 572 |
| Rechazo | 572, 626 | 400 de cada proveedor |

## Pagarés, cheques y letras (TS5)

Un **efecto** (`Efecto`) es un pagaré, un cheque o una letra: recibido de un cliente (`Cobro`) o emitido a un proveedor (`Pago`). Documenta uno o varios vencimientos (`PartidaEfecto`) y tiene su número de registro, correlativo por
empresa y sentido, además del número del propio documento.

- **No salda la factura.** Queda pendiente hasta que se cobra o se carga. Mientras, la cartera la enseña con el vencimiento del efecto y no se puede cobrar por otro medio, incluir en una remesa, compensar ni anular (`movimiento.en_remesa`,
  `factura.en_remesa`, `gasto.en_remesa`).
- **Registro.** Los vencimientos de un tercero se reparten entre los efectos que entrega, por fecha (`RepartoEfectos`). La suma debe ser la misma (`efecto.importe_distinto`). Un efecto puede cubrir solo una parte: el resto sigue libre.
  Los abonos se descuentan. El mismo número, clase y tercero no se repite mientras esté en vigor (`efecto.repetido`). Solo documentos en euros.
- **Cobro o cargo.** Uno o varios a la vez, cada uno en su vencimiento o todos en una fecha, con las comisiones de la entidad. Una operación por efecto, de origen `Efecto`.
- **Devolución.** De los que están en cartera o ya cobrados, con su motivo y sus gastos, que se pueden reclamar al cliente (partida de cartera `GastosDevolucion`). Si se había cobrado, es otra operación, en negativo y con su fecha. Se
  deshace anulando esa operación; si no se había cobrado, con `restituir`.
- **Renovación.** Uno o varios, en cartera o devueltos, se sustituyen por otros, con intereses. Los intereses son una partida propia de la cartera (`Intereses`), sin IVA, que se retira si se anula el efecto que la lleva sin cobrarse.
- **Entrega.** De los emitidos se anota cuándo se entregan.
- **Anulación.** Solo en cartera y con motivo. Libera sus vencimientos.

| Asiento | Debe | Haber |
|---|---|---|
| Recepción de un pagaré o una letra | 4310 | 430 |
| Cobro | 572, 626 | 4310 |
| Devolución de uno cobrado | 430, 626 | 572 |
| Emisión de un pagaré o una letra | 400 | 401 |
| Cargo | 401, 626 | 572 |
| Intereses de una renovación | 430 (669) | 769 (400) |

Los cheques no tienen asiento de registro: se contabilizan al ingresarlos o al cargarse, contra 430 o 400. Devuelto o renovado sin cobrar, el asiento de registro se revierte ese día; anulado, en su fecha.

**Pantallas.** «Pagarés y cheques» (`/efectos`), con recibidos y emitidos: el cobro, la devolución y la renovación de los seleccionados. Se registran desde ahí o desde la cartera, con los vencimientos seleccionados. La factura enlaza el efecto
que documenta cada vencimiento.

| Método | Ruta | Descripción |
|---|---|---|
| `GET` · `POST` | `/tesoreria/efectos` | Lista (`sentido`, `estado`, `vivos`, `desde`, `hasta`, `cuenta`, `tercero`, `texto`) y registro de uno o varios. |
| `GET` · `PUT` | `/tesoreria/efectos/{id}` | Su ficha y la corrección de sus datos, en cartera; después, solo las observaciones. |
| `GET` | `/tesoreria/efectos/{id}/asiento` | Su asiento de registro. |
| `POST` | `/tesoreria/efectos/liquidar` · `/devolver` · `/renovar` | De uno o varios. |
| `POST` | `/tesoreria/efectos/{id}/entregar` · `/anular` · `/restituir` | |

Hace falta `cobro.registrar` para los recibidos y `pago.registrar` para los emitidos. Con `informe.leer` se consultan.

## Composición

Tesorería consulta los totales de los documentos a **Facturación** (`IConsultaFacturas`) y **Gastos**
(`IConsultaGastos`); no duplica esa información. Guarda solo los movimientos. Para las remesas SEPA
también lee **Terceros** (`IConsultaClientes` y los mandatos SEPA de cada cliente) y **Organización**
(`IConsultaEmpresas`, para los datos de cobro del acreedor). A su vez, Tesorería da a Terceros el uso
de los mandatos (`IConsultaUsoMandatos`).

## Cajas del mostrador

La apertura, los apuntes, el arqueo y los cierres de las cajas están en `cajas.md`. Un cobro, un pago o una devolución pueden decir en qué caja se hacen (`cajaId`).

## Persistencia

Esquema **`tesoreria`**:

- `movimiento` (RLS por empresa): un movimiento referencia el documento por tipo (Factura/Gasto) e id. La migración
  `CobrosEnDivisa` le añade `divisa`, `importe_divisa` y `diferencia_cambio`; lo que ya había queda en euros y sin diferencia.
  `CompensacionDeFacturas` le añade `compensacion_id`, el mismo en los dos movimientos de un descuento entre facturas.
- `operacion` (RLS por empresa; único por `empresa_id, serie, ejercicio, numero` y contador): partidas y conceptos en `jsonb`. `movimiento` y `apunte_caja` la referencian con `operacion_id`, y `movimiento` guarda el
  plazo que salda (`numero_vencimiento`). Migración `OperacionesDeTesoreria`, que también numera lo que ya había.
- `remesa_pago` (RLS por empresa; único por `empresa_id, numero`) y su hija `linea_remesa_pago` (índice único parcial sobre el vencimiento
  con estado `Incluida`). Migración `RemesasDePago`, que añade a `cuenta_bancaria` la versión de los ficheros SEPA (`version_sepa`).
- `efecto` (RLS por empresa; único por `empresa_id, sentido, registro`) y su hija `partida_efecto`. Migración `PagaresYCheques`.
- `remesa_adeudos` (RLS por empresa; único por `empresa_id, numero`) y su hija
  `linea_remesa_adeudos` (índice único parcial `ux_linea_remesa_vencimiento_vivo` sobre
  `tipo_documento, documento_id, numero_vencimiento` donde `estado = 'Incluida'`). Migración
  `RemesasAdeudosPorVencimiento`. `MandatoEnAdeudos` añade a la línea `mandato_id`,
  `mandato_referencia`, `iban` y `secuencia` (índice `ix_linea_remesa_mandato`) y amplía la secuencia
  de la remesa para `VARIAS`.

## Tests

- **Operaciones** (`OperacionTesoreriaTests`, `RepartoPlazosTests` y `OperacionesTesoreriaEndpointsTests`): varios vencimientos con comisión, abonos y descuentos, corrección, anulación, traspasos, movimientos directos,
  asientos, cierre de caja, remesas, permisos, periodos cerrados y varios a la vez.
- **Remesas de adeudos** (`RemesaAdeudosTests`, `FicheroAdeudosTests`, `RemesasDeCobroEndpointsTests`, `RemesaPorVencimientoTests`, `RemesaSepaEndpointsTests`, `CondicionesRemesaTests`): al cobro y al descuento,
  comisiones con IVA, devoluciones antes y después de cobrar, gastos reclamados, fichero del banco, quitar adeudos, permisos y dos devoluciones a la vez.
- **Pagarés y cheques** (`EfectoTests`, `PagaresYChequesEndpointsTests`): reparto, asientos, cobro con comisión, devolución antes y después de cobrar, gastos reclamados, renovación con intereses, anulación, permisos y varios a la vez.
- **Unitarios**: validación de importe y derivación del estado de saldo; qué euros salda lo que se paga en otra moneda;
  devoluciones, descuentos entre facturas y lo que queda a favor en cada vencimiento.
- **Integración**: cobro parcial → total (Parcial → Liquidado), rechazo de sobrepago (409),
  consulta de saldo y pago de un gasto. En dólares: cobro parcial y final con ganancia y pérdida, por vencimientos, al
  cambio del día, en lista, cartera, portal, cierre de caja e informe; al rectificar y al deshacer; y varios a la vez.
  Lo que está a favor (`SaldosAFavorEndpointsTests`): devolverlo y descontarlo por partes y en los dos sentidos, en dólares
  con cambios distintos, desde la conciliación, lo que va en una remesa, varios a la vez y deshacerlo.
