# Cajas del mostrador

Dónde se cobra en metálico: cada caja se **abre** con el cambio que hay en el cajón, se apuntan las **entradas y salidas** de dinero que no son de una venta y al final se **cierra contando**. Lo que falta o sobra queda escrito.

En la interfaz: **Tesorería › Mostrador › Cajas** y **Cierres de caja**. En el puesto de venta, el botón **Caja …**.

Son **opcionales**. Mientras la empresa no dé de alta ninguna, el mostrador funciona sin ellas. En cuanto hay una en uso, lo que se cobra en el mostrador va siempre a una caja abierta.

## La ficha de una caja

| Dato | Para qué |
|---|---|
| Almacén | De dónde sale lo que se vende en ella. Sin él, del principal |
| Centro de coste | Si lo tiene, toda la venta de esa caja va a él |
| Serie de los tickets y de las facturas | La numeración propia de un punto de venta (art. 6.1.a del Reglamento de facturación). Manda sobre la del cliente. Los tickets y las facturas no pueden ir en la misma serie (art. 7). Se eligen entre las que hay en [Series y numeración](numeracion-series.md) |
| Cuenta contable | Su subcuenta de la 570. Sin escribirla, la siguiente libre |
| Fondo habitual | Lo que se deja en el cajón para dar cambio |
| Avisar si hay más de | Desde ese efectivo, el puesto de venta propone sacar una parte |
| Con qué se cobra | Las formas de pago que admite. Sin marcar ninguna en especial, todas |
| Se cierra a ciegas | Quien cuenta no ve lo que debería haber hasta que la cierra |

Una caja que se ha abierto alguna vez no se borra: se da de baja. Abierta, tampoco se puede dar de baja.

## Un día de caja

1. **Abrir.** Se escribe lo que hay en el cajón, o se cuenta por billetes y monedas. Se propone lo que se dejó la última vez; si no coincide, la diferencia queda en el cierre.
2. **Vender.** Cada puesto recuerda en qué caja está. Varias personas pueden cobrar en la misma. Los artículos que se ofrecen son los del almacén de la caja.
3. **Entradas y salidas.** Cambio, banco, caja fuerte, una compra, un anticipo. No se puede sacar más de lo que hay.
4. **Cerrar.** Se cuenta el efectivo y se confirma lo que suma cada otra forma de pago (el total del datáfono, los Bizum). Se dice cuánto se deja: el resto se lo lleva quien la cierra. Sale el resultado y se puede imprimir en el papel
   de los tickets.

Lo que **debería haber** de cada forma de pago es la suma de sus cobros, menos lo que se ha devuelto o pagado con ella. En efectivo se añade el fondo y lo que ha entrado, y se quita lo que ha salido.

**Ingresar en el banco** desde una caja, o sacar cambio de él, es un traspaso: si se dice la cuenta bancaria, sale numerado (`MT`) y cuenta en el saldo de las dos. Entre dos cajas se registra como traspaso desde Tesorería.

Con la contabilidad completa y «Contabilizar tesorería», **el cierre lleva un solo asiento** con todo lo del turno: cobros y pagos, entradas y salidas, lo que falta (659) o sobra (759) y lo que se retira. La caja queda con el fondo en su
subcuenta de la 570.

## Cobros y pagos fuera del mostrador

Al apuntar un cobro, una devolución o el pago de un gasto se puede decir en qué caja entra o de cuál sale, si hay alguna abierta. En efectivo se propone la de ese puesto, o la única que haya abierta. Así cuadra una factura que un cliente
viene a pagar a la tienda o el hielo que se compra con dinero del cajón.

Un cobro hecho en una caja que ya se ha cerrado no se deshace (`movimiento.caja_cerrada`): se vuelve a abrir el cierre o se apunta una devolución.

## Volver a abrir un cierre

Quien puede gestionar las cajas vuelve a abrir **el último** cierre de una, diciendo por qué. Se borra lo contado y hay que cerrarla otra vez. En **Cambios** queda quién lo hizo, cuándo y lo que había. Su asiento se revierte y sale otro al cerrarla de nuevo.

## El límite de los pagos en efectivo

Una operación de **1.000 € o más** en la que una de las partes sea una empresa o un profesional no se puede pagar en efectivo, ni una parte (Ley 7/2012, art. 7). Son 10.000 € si quien paga es un particular que justifica que no tiene su
domicilio fiscal en España. Cuenta lo que suma toda la operación aunque se pague en varias veces, y la multa es del 25 % de lo pagado en efectivo, para las dos partes.

- En el **puesto de venta** no se ofrece el efectivo desde ese importe, y el servidor lo rechaza. Para el límite de 10.000 € el cliente tiene que ir identificado, ser un particular y vivir fuera.
- En **Cobros** y en **Pagos** se avisa, pero no se impide: el dinero ya ha cambiado de manos y hay que apuntarlo.

## API

| Método | Ruta | Permiso | Para qué |
|---|---|---|---|
| `GET` | `/cajas`, `/cajas/{id}` | `factura.leer` | Las cajas, y si están abiertas |
| `POST` `PUT` `DELETE` | `/cajas`, `/cajas/{id}` | `caja.gestionar` | Alta, cambio (basta con lo que cambia) y borrado |
| `POST` | `/cajas/{id}/baja`, `/cajas/{id}/reactivar` | `caja.gestionar` | |
| `POST` | `/cajas/{id}/abrir` | `cobro.registrar` | `{ fondo, nota? }` |
| `GET` | `/cajas/{id}/turno` | `cobro.registrar` | Cómo va la que está abierta |
| `PUT` | `/cajas/{id}/turno/fondo` | `cobro.registrar` | Corregir lo que había al abrir |
| `POST` `DELETE` | `/cajas/{id}/turno/apuntes`, `…/{apunteId}` | `cobro.registrar` | `{ tipo, motivo, importe, concepto? }` |
| `POST` | `/cajas/{id}/cerrar` | `cobro.registrar` | `{ contado: [{ metodo, importe }], fondoFinal, desglose?, nota? }` |
| `GET` | `/cajas/cierres`, `/cajas/cierres/{id}` | `cobro.registrar` | Lista (`cajaId`, `desde`, `hasta`, `conDiferencia`) y detalle |
| `GET` | `/cajas/cierres/lista.pdf`, `/cajas/cierres/lista.csv` | `cobro.registrar` (y `datos.exportar` la hoja) | El listado |
| `GET` | `/cajas/cierres/{id}/pdf`, `…/pdf?rollo=true`, `…/rollo.svg` | `cobro.registrar` | El cierre, en A4 o en el papel de 80 mm |
| `PUT` | `/cajas/cierres/{id}/nota` | `cobro.registrar` | |
| `POST` | `/cajas/cierres/{id}/reabrir` | `caja.gestionar` | `{ motivo }` |

`POST /tickets`, `/cobros`, `/pagos` y `/facturas/{id}/devolver` admiten `cajaId`. El permiso **`caja.gestionar`** es nuevo y de entrada solo lo tiene el propietario.

## Por dentro

Vive en Tesorería: `Caja` y `TurnoCaja` (con sus `ApunteCaja`), y cada `Movimiento` lleva el turno en el que se hizo (`turno_caja_id`), igual que la factura del mostrador. No se guarda lo que debería haber: se calcula siempre de los cobros, y
al cerrar se guarda lo contado.

Vender y cerrar a la vez no descuadra: los dos toman el turno de esa caja (`Turnos.De("caja", id)`), el ticket antes de pedir número. Si se cierra primero, el ticket no se emite (`caja.cerrada`) y sigue en la pantalla.

Las diferencias aún no van a la contabilidad: irán con los asientos de cobros y pagos.

Migraciones `CajasDelMostrador` (Tesorería) y `TurnoDeCajaEnFactura` (Facturación). Pruebas: `CajasTests`, `CajasEndpointsTests` y, en la pantalla, `cajas.test.tsx`.
