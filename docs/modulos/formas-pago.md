# Formas de pago (código, medio, uso, plazos y pago automático)

Catálogo de **modalidades de cobro y pago** por empresa. Cada forma dice **con qué medio** se cobra o se
paga (recibo domiciliado, transferencia, confirming, pagaré, efectivo…), **para qué vale** (cobros a
clientes, pagos a proveedores o ambos), **cuándo vence** (al contado, en plazos iguales o con un
porcentaje por plazo, a fin de mes y en un día de pago fijo) y si el documento se da **por cobrado o
pagado** al emitirlo. Cada cliente y proveedor tiene su forma habitual (y la de sus condiciones en cada
empresa), y se puede cambiar en cada documento.

El catálogo vive en el módulo **Organización** (como las series). El cálculo de fechas e importes está en
`AlxorCore.Nucleo.Comun.CalendarioVencimientos`, y el medio y el uso en `AlxorCore.Nucleo.Comun.MediosPago`,
que comparten Facturación, Gastos y Tesorería. El pago automático se registra a través del puerto
`IPagosAutomaticos`, implementado por **Tesorería**.

## Modelo

`FormaPago` { **Codigo**, Nombre, **Medio**, **Uso**, GeneraVencimiento, DiasVencimiento, NumeroPlazos,
DiasEntrePlazos, DiaPagoFijo, **FinDeMes**, **Tramos**, RegistrarPagoAutomatico, Activo }.
Multiempresa (RLS por empresa). Se desactiva en vez de borrarse, y se puede **reactivar**.

| Campo | Qué es |
|---|---|
| `Codigo` | Hasta 10 caracteres (letras, dígitos, `-`, `.`, `_`), en mayúsculas y **único en la empresa**, también frente a las desactivadas. Vacío al dar de alta → el siguiente numérico con dos cifras (`01`, `02`…). Editar sin código lo conserva. |
| `Medio` | `NoIndicado`, `Transferencia`, `Domiciliacion` (recibo domiciliado), `Confirming`, `Pagare`, `Efectivo`, `Tarjeta`, `Cheque`, `Compensacion`, `Otro`. Decide en qué fichero bancario va (ver abajo). La numeración coincide con el medio habitual del proveedor (`FormaPago` de Terceros, que suma `Cheque` y `Compensacion`). |
| `Uso` | `Ambos`, `Cobros` (solo clientes) o `Pagos` (solo proveedores). |
| `GeneraVencimiento` | `false` = al contado: vence en la fecha del documento, sin plazos, fin de mes ni día fijo. |
| `DiasVencimiento`, `NumeroPlazos` (1–36), `DiasEntrePlazos` | **Plazos iguales**: 30 / 3 / 30 = 30/60/90 días; el último plazo absorbe el redondeo. |
| `Tramos` | **Porcentaje por plazo**: de 2 a 36 tramos `{dias, porcentaje}` (días de 0 a 3650 en orden no decreciente; porcentajes > 0, con 2 decimales, que suman **100**). Con tramos, `DiasVencimiento` es el del primero, `NumeroPlazos` su número y `DiasEntrePlazos` 0. Ej.: 30 % a 0 días y 70 % a 60. |
| `FinDeMes` | Cada vencimiento pasa al último día de su mes. Se aplica **antes** del día de pago fijo (30 días fin de mes, día 10 → el 10 del mes siguiente). |
| `DiaPagoFijo` | 1–31: cada vencimiento se mueve a ese día del mes (si ya pasó, al mes siguiente). |
| `RegistrarPagoAutomatico` | Al emitir/registrar se registra el cobro o pago por el **total** en la fecha del documento, con el **medio** como método (entra así en el cierre de caja: «Efectivo», «Tarjeta»…; «Contado» si no tiene medio). |

`ResumenPlazos` lo dice en una línea: «Contado», «30/60/90 días», «30 % a 0 d · 70 % a 60 d, fin de mes»,
«30 días, día 10».

## Efectos en tesorería: el medio decide el fichero

| Medio | Remesa de recibos (cobros) | Transferencias SEPA (pagos) | Confirming (pagos) |
|---|---|---|---|
| Sin indicar / Otro | sí | sí | sí |
| Recibo domiciliado | **sí** | no: lo carga el proveedor | no |
| Transferencia | no | **sí** | no |
| Confirming | no | no | **sí** |
| Pagaré, Efectivo, Tarjeta, Cheque, Compensación | no | no | no |

- **Cobros**: una factura cuya forma no admite recibos sale en la cartera de remesas como no domiciliable,
  con el motivo «se cobra por transferencia (forma de pago «Transferencia 30»), no con recibo domiciliado.»
- **Pagos** (`GET /tesoreria/pagos/pendientes`): el medio es el de la forma del gasto o, si no la tiene (o
  no dice medio), el **habitual del proveedor**. Cada gasto dice `medio`, `formaPago`, `pagable`/`motivo`
  (recibo domiciliado, pagaré… no salen en ningún fichero), `transferible`/`motivoTransferencia` y
  `confirmable`/`motivoConfirming`. Las transferencias y el confirming dejan fuera, con el motivo, lo que no es de su medio.

## Cómo se resuelve al emitir/registrar

1. Se toma la forma **indicada** en el documento; si no, la de las **condiciones del tercero en la empresa**;
   si no, su **habitual** (`FormaPagoDefectoId`); sin ninguna, los días indicados en el documento.
2. **Uso**: una forma indicada que no vale (solo de pagos en una factura o un ticket; solo de cobros en un
   gasto) → **400** `forma_pago.uso_incompatible`. Si viene de la ficha o de las condiciones, no se aplica
   (se sigue como sin forma). Las condiciones del tercero no admiten una forma de otro uso
   (`condiciones.forma_pago_uso`).
3. **Ventas** (`EmitirFactura`, `EmitirTicket`): la factura guarda la forma (`FormaPagoId`,
   `FormaPagoNombre`) y sus plazos (`Vencimientos`); vence con el **último** plazo. La rectificativa hereda
   la forma de la original. Si el límite de riesgo obliga al contado, la forma queda «Contado (límite de
   riesgo superado)».
4. **Compras** (`RegistrarGasto` y su edición): igual, con las condiciones del proveedor.
5. Ventas y compras resuelven los plazos con el mismo `PlazosPago.Resolver` (Organización): forma (con sus
   tramos y fin de mes), condiciones del tercero en la empresa (días y días de pago del mes) y, sin forma,
   los días indicados.
6. **Impresa**: la factura en PDF dice «Forma de pago: …» en la cabecera y, con más de un plazo, el bloque
   «Vencimientos» (n.º, fecha e importe de cada uno).

## API

| Método | Ruta | Auth | Descripción |
|---|---|---|---|
| `GET` | `/formas-pago` | autenticado | Lista las activas. `?uso=cobros\|pagos` deja las que valen para eso (las de `Ambos` también); `?inactivas=true` incluye las desactivadas. Uso desconocido → 400 `forma_pago.uso_invalido`. |
| `GET` | `/formas-pago/{id}` | autenticado | Una forma de la empresa (también desactivada). **404** si no existe. |
| `POST` | `/formas-pago/simulacion` | autenticado | `{forma, importe, fecha?}` → `{resumenPlazos, vencimientos: [{numero, fecha, importe, porcentaje}]}` sin guardar nada; la forma puede estar a medio escribir. Importe ≤ 0 → 400 `forma_pago.simulacion_importe`; forma mal definida → su error. |
| `POST` | `/formas-pago` | `empresa.ajustes` | Crea. **201**. Código repetido → **409** `forma_pago.codigo_repetido` («El código «01» ya es de la forma de pago «Contado»»). |
| `PUT` | `/formas-pago/{id}` | `empresa.ajustes` | Actualiza solo lo enviado. `activo: true` la reactiva, `false` la desactiva. |
| `DELETE` | `/formas-pago/{id}` | `empresa.ajustes` | Desactiva. **204** |

Errores de validación: `forma_pago.codigo_largo`, `codigo_invalido`, `medio_invalido`, `uso_invalido`,
`nombre_vacio`, `dias_invalidos`, `plazos_invalidos`, `dias_entre_plazos_invalidos`, `dia_pago_invalido`,
`tramos_numero`, `tramo_dias`, `tramos_orden`, `tramo_porcentaje`, `tramos_suma`.

Además, `/facturas`, `/tickets` y `/gastos` aceptan `formaPagoId` (y `GET /facturas/{id}` devuelve
`formaPagoId`, `formaPagoNombre` y `vencimientos`); `/clientes` y `/proveedores` aceptan `formaPagoDefectoId`.

## Persistencia

- Tabla **`organizacion.forma_pago`** (RLS por empresa): columnas `codigo`, `medio` y `uso` (texto),
  `fin_de_mes`, `tramos` (texto `dias:porcentaje;…`, cultura invariante; vacío = sin tramos) e índice único
  `ux_forma_pago_empresa_codigo` (empresa, código).
- Migración `FormaPagoCompleta`: a las formas existentes les da código `01`, `02`… por empresa (por nombre)
  y el medio que dice su nombre («recibo», «domiciliación» → recibo domiciliado; «transferencia»;
  «confirming»; «pagaré»; «efectivo», «metálico»; «tarjeta»; «cheque», «talón»); el resto, sin indicar.
- `facturacion.factura`: `forma_pago_id` y `forma_pago_nombre` (migración `FacturaFormaPago`).
- `forma_pago_defecto_id` en `terceros.cliente` y `terceros.proveedor`.

## UI

- **React → Formas de pago**: lista con código, nombre, medio, uso, vencimientos y «al emitir»; filtro
  «Todas / De cobro / De pago», búsqueda e «Incluir inactivas». La **ficha** tiene dos pestañas:
  - **Datos**: código (propone el siguiente), nombre (y el que lleva en los documentos en otro idioma, ver
    `idiomas-documentos.md`), uso, medio (con lo que hace en remesas y ficheros) y
    «Dar por cobrado o pagado al emitir el documento».
  - **Vencimientos**: «Al contado / Plazos iguales / Porcentaje por plazo» (tabla de plazos con días y %,
    añadir y quitar, suma), fin de mes y día de pago fijo; a la derecha, la **prueba de vencimientos** con
    un importe y una fecha (la misma cuenta que al facturar).
  - Pie: Desactivar / Reactivar.
- La ficha se abre sola en `/app/ficha/forma-pago/{id|nuevo}`: la **interfaz clásica** (Ajustes → Formas de
  pago, con código, medio, uso y vencimientos) la usa en un marco a pantalla completa; su antiguo diálogo se
  ha retirado.
- Los desplegables ofrecen solo las formas de su uso: factura y ficha/condiciones del cliente, de cobro;
  gasto y ficha/condiciones del proveedor, de pago (React y clásica).
- **Remesas**: los cobros que no van por recibo dicen «Se cobra por transferencia»; los pagos, «Se paga por
  recibo domiciliado», «Por confirming» o «Por transferencia», y solo se eligen en el fichero de su medio.
- El medio habitual del proveedor (ficha → Compra y pago) suma Cheque y Compensación.

## Tests

- **Unitarios**: `FormaPagoTests` (contado, nombre, días, desactivar) y `FormaPagoCompletaTests` (20: tramos
  —importes, fechas, plazos derivados, validaciones—, contado sin tramos ni fin de mes, fin de mes y su orden
  con el día fijo, resumen, medio y uso, código —normalización, errores, siguiente—, `PlazosPago` con tramos,
  simulación y la matriz de medios).
- **Integración**: `FormasPagoEndpointsTests`, `FormasPagoPlazosEndpointsTests`, `CarteraMultiplazoEndpointsTests`
  y `FormasPagoCompletasTests` (8: código autonumerado, único y normalizado; uso, consulta y reactivación;
  tramos y simulación; factura con tramos, fin de mes, nombre y PDF; uso incompatible en factura, gasto y
  condiciones; remesa de recibos por medio; pagos por medio y medio habitual; cobro automático en caja con su medio).
- **React**: `formas-pago.test.tsx` (10) y `remesas-medios.test.tsx` (2). **Clásica**: `formasPago.test.ts` (3).
