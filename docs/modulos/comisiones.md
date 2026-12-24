# Comisiones de comerciales

Informe que **calcula las comisiones** de los comerciales en un periodo, cerrando el círculo del maestro
de comerciales (ver *Terceros → Comerciales / agentes*): se dan de alta con su **comisión general** y sus
**comisiones particulares** (por cliente, por familia de artículos o por ambas) y se asignan a los clientes;
este informe dice cuánto le corresponde a cada uno.

## Cálculo

Cada factura del periodo que cuenta como venta (no anulada; una rectificativa, por la diferencia con la que corrige) se atribuye al **comercial
fijado en la propia factura** (`Factura.ComercialId`, tomado al emitir del cliente o elegido a mano), de
modo que la comisión es de quien hizo la venta aunque después cambie el comercial habitual del cliente.

- **Facturas emitidas desde T7b1** (`ComisionCongelada`): cada línea guarda el **% que le tocó al emitirla**
  según las reglas del comercial en ese momento (cliente + familia → cliente → familia más cercana →
  la del artículo → la de su familia → general; A8a). La del artículo y la de la familia están en sus fichas: sirven
  para pagar menos lo que deja poco o más lo que interesa vender. La comisión de la factura es la suma de `base de la línea × % de la línea`. Cambiar una regla
  no altera lo ya facturado; la rectificativa conserva el % de la original en lo que corrige.
- **Facturas anteriores y tickets** (sin % por línea): `base imponible × comisión general del comercial`.
  Si la factura no guardaba comercial, cuenta el **comercial actual del cliente**.

```
comisión del comercial = Σ facturas congeladas (Σ base de línea × % de línea)
                       + Σ resto de facturas (base imponible × % general)
```

- Las facturas sin comercial se agrupan en «Sin comercial» (sin comisión), para que la base cuadre con el
  total facturado.
- Se calcula sobre la **base imponible** (no sobre el total con IVA).
- **% medio** = comisión × 100 / base facturada: muestra el efecto de las reglas particulares frente al %
  general.

## Pantalla

*Análisis de gestión → Cobros y pagos* (clásica) e *Informes* (React) muestran la tabla **«Comisiones de
comerciales»**: código, comercial (con su clase, vendedor o agente), de quién depende, % general, nº de
facturas, base facturada, % medio y comisión; con el total al pie. El periodo es el del selector de año.

## API

- `GET /informes/comisiones?desde=&hasta=` — por comercial: `Codigo`, `Comercial`, `Tipo`, `Responsable`,
  `ComisionPorcentaje` (general), `NumFacturas`, `BaseFacturada`, `PorcentajeMedio` y `Comision`; más los
  totales `BaseTotal` y `ComisionTotal`. Sin fechas, usa el ejercicio en curso.

# Liquidaciones de comisiones (T7b2)

El informe dice cuánto ha generado cada comercial; la **liquidación** es el documento con el que se le paga
y que **congela** lo pagado, para que no se le vuelva a pagar y para que lo que cambie después (una factura
anulada, una rectificativa, un cobro que llega tarde) se regularice en la siguiente. Es como lo trata
Hispatec: liquidación por agente y periodo, a la emisión o al cobro, y factura del agente como gasto.

## Devengo: cuándo se gana la comisión

Cada comercial tiene en su ficha (pestaña Datos, «Devengo de la comisión») su **devengo**:

| Devengo | Qué entra en un periodo `desde`–`hasta` |
|---|---|
| **Al facturar** (`AlFacturar`, por defecto) | las facturas emitidas en el periodo, con toda su comisión |
| **Al cobrar** (`AlCobrar`) | las emitidas hasta `hasta`, en proporción a lo cobrado de cada una **hasta ese día** (cobros de Tesorería con fecha ≤ `hasta`) |

Al cobrar, una factura cobrada a medias da la mitad de su comisión; cuando se cobre el resto, la otra mitad
sale en la liquidación del periodo en que se cobró. Un abono (factura en negativo) resta su comisión entera,
se cobre o no. Los vendedores de la casa suelen ir al facturar; los agentes externos, al cobrar.

## Cálculo de lo pendiente

Para cada comercial (`CalculoComisiones.Pendientes`, puro y probado aparte):

```
ganado(factura)     = comisión de la factura × parte devengada      (parte = 100 % al facturar; cobrado/total al cobrar)
pendiente(factura)  = ganado(factura) − ya liquidado por esa factura en liquidaciones emitidas
```

- La **comisión de la factura** es la del informe: la suma de sus líneas con el % congelado al emitirla o,
  en las antiguas y en los tickets, la base por la comisión general.
- Una factura **anulada o rectificada** ya no cuenta (comisión 0): si se le había liquidado, su línea sale
  en negativo y **resta** en la siguiente liquidación; la rectificativa entra como factura nueva con su
  propia comisión. Por ejemplo, una factura de 100 € de comisión liquidada en el 2.º trimestre y rectificada
  en el 3.º por otra de 50 € da en el 3.º: −100 (la original) y +50 (la rectificativa).
- Una factura **ya liquidada** fuera del periodo vuelve a salir solo si su pendiente no es 0 (anulación,
  rectificación o cobro posterior); las que están al día no salen.
- **Dueño de la factura**: el comercial al que ya se le liquidó; si no se le liquidó a nadie, el de la
  factura (o el actual del cliente si la factura no lo guardaba). Si una factura liquidada a uno pasara a
  otro, al primero se le descuenta y al segundo se le liquida.
- El total puede ser **negativo** («a favor de la empresa»): se liquida igual, para dejar constancia, y se
  descuenta de lo que se le pague.

## La liquidación

- **Número** por empresa y ejercicio de la fecha: serie `LC`, `LC-2026-00001`.
- **Cabecera** congelada: comercial (código y nombre a esa fecha), si es agente, el devengo, el periodo, la
  fecha (no anterior al comienzo del periodo) y observaciones (hasta 500).
- **Líneas**, una por factura, en orden: número y fecha de la factura, cliente, base de la venta, comisión
  de la factura, % devengado, ya liquidado e **importe** que liquida esta. Total = Σ importes.
- Validaciones: periodo al revés (`liquidacion_comisiones.periodo`), fecha anterior al periodo
  (`liquidacion_comisiones.fecha`), nada que liquidar (`liquidacion_comisiones.vacia`), observaciones
  largas (`liquidacion_comisiones.observaciones_largas`), comercial que no existe (404
  `comercial.no_encontrado`).

### Factura del agente

Un agente externo factura sus comisiones. Al liquidar (o después, desde el detalle) se puede **registrar su
factura**: se crea un **gasto** a nombre de su **ficha de acreedor** (la que tiene enlazada su ficha de
comercial) por el importe de la liquidación, con el **número y la fecha de su factura** y el concepto
«Comisiones LC-… (desde a hasta)». El **IVA y la retención** los pone la ficha del acreedor como en
cualquier gasto (un comisionista: IVA 21 % y, si es persona física, IRPF 15 %): 100 € de comisión dan base
100, cuota 21, retención 15 y total 106. El gasto sigue su vida normal (vencimientos, pago, 303, 111, 347,
SII y asiento).

- Solo agentes (`liquidacion_comisiones.no_agente`), con ficha de acreedor
  (`liquidacion_comisiones.sin_acreedor`), por un importe a favor del agente
  (`liquidacion_comisiones.a_favor_empresa`) y una vez (409 `liquidacion_comisiones.ya_facturada`).
- Si el gasto se **anula** desde Gastos, la liquidación queda sin factura y se puede registrar otra.

### Anular

`Anular` pide **motivo** (`liquidacion_comisiones.sin_motivo`). La liquidación queda **anulada** (con fecha y
motivo, sigue numerada y se puede imprimir con la marca «ANULADA») y lo que liquidaba **vuelve a estar
pendiente**. Si tenía factura del agente, se anula ese gasto; si el gasto ya no se puede anular (por
ejemplo, porque ya tiene pagos) no se anula nada: 409 `liquidacion_comisiones.factura_agente` con el
motivo. Una liquidación anulada no se vuelve a anular (409 `liquidacion_comisiones.anulada`).

### Impreso

PDF A4 (`GET …/pdf`, `liquidacion-comisiones-LC-….pdf`): emisor; «LIQUIDACIÓN DE COMISIONES» con número,
fecha y periodo; recuadro del comercial o agente (NIF, domicilio, email); recuadro «Base de cálculo» (al
facturar o al cobrar); tabla de facturas (la columna «% cobr.» solo al cobrar); total «IMPORTE A LIQUIDAR» o
«A FAVOR DE LA EMPRESA»; recuadro de la factura del agente (número, base, IVA, retención y total);
observaciones, motivo de anulación y líneas de firma.

## Pantallas

- React **Comisiones** (`/app/comisiones`, en el menú tras Comerciales): selector de periodo (mes,
  trimestre, año o fechas), total pendiente, tabla **«Pendiente por comercial»** (código, comercial, clase,
  devengo, nº de facturas, base y pendiente) con **«Liquidar a …»**, que abre su ficha en la pestaña
  Liquidaciones con ese periodo; y la lista **«Liquidaciones de comisiones»** («Incluir anuladas»), con su
  detalle.
- Ficha del comercial, pestaña **Liquidaciones** (solo al editar): lo pendiente del periodo con sus líneas;
  el formulario (fecha, observaciones y, en un agente con ficha de acreedor, «Registrar su factura de
  comisiones» marcado con su nº y fecha); el botón dice lo que hace («Liquidar 27,00 €» o «Liquidar a favor
  de la empresa (−12,00 €)»); debajo, sus liquidaciones. El **detalle** muestra cabecera, líneas con total,
  la factura del agente y los botones Imprimir, Registrar su factura, Anular (pide el motivo) y Cerrar.
- Clásica: *Análisis de gestión → Cobros y pagos*, tabla de comisiones con un botón **Liquidar** por
  comercial que abre su ficha React en la pestaña Liquidaciones con el periodo del informe; al cerrarla se
  recarga el análisis.
- Ver liquidaciones pide `InformeLeer`; liquidar, registrar la factura y anular, `GastoGestionar`.

## API

- `GET /comisiones/pendiente?desde=&hasta=` — resumen por comercial (sin líneas); con `comercialId=`, lo
  de ese comercial con sus líneas. Sin fechas, el mes anterior.
- `GET /comisiones/liquidaciones?comercialId=` · `GET /comisiones/liquidaciones/{id}` (con líneas y factura
  del agente) · `GET /comisiones/liquidaciones/{id}/pdf`.
- `POST /comisiones/liquidaciones` `{ comercialId, desde, hasta, fecha?, observaciones?,
  registrarFacturaAgente?, numeroFacturaAgente?, fechaFacturaAgente? }` → 201. Si la factura del agente no
  se puede registrar no se liquida nada; si la liquidación no se puede guardar, el gasto creado se anula.
- `POST /comisiones/liquidaciones/{id}/factura-agente` `{ numero?, fecha? }`.
- `POST /comisiones/liquidaciones/{id}/anular` `{ motivo }`.

## Persistencia

Esquema `facturacion`: tabla `liquidacion_comisiones` (RLS por empresa; único `(empresa_id, ejercicio,
numero)`; índices por comercial y por gasto) y `linea_liquidacion_comisiones` (propiedad de la
liquidación, con `orden` e índice por factura). En Terceros, `comercial.devengo` (`AlFacturar` por defecto).
Migraciones `ComercialDevengo` y `LiquidacionesComisiones`. Tesorería da lo cobrado de cada factura hasta
una fecha (`LiquidadoPorDocumentosAsync(tipo, ids, hasta)`). Un comercial con liquidaciones no se puede
eliminar (409 `comercial.en_uso`, «liquidaciones de comisiones»).

## Pruebas

- Unitarias Facturación: `CalculoComisionesTests` (9: al facturar, lo ya liquidado, liquidada y anulada
  después aunque sea de otro periodo, anulada nunca liquidada, comisión que sube, al cobrar con facturas
  anteriores, cobro posterior a la liquidación, cobro de más, abono) y `LiquidacionComisionesTests` (11:
  orden y número por ejercicio, validaciones, factura del agente una vez, vendedor, a favor de la empresa,
  quitar la factura, anular). Terceros: `ComercialTests` (devengo por defecto, cambio e inválido).
- Integración `LiquidacionesComisionesTests` (6): una factura no se liquida dos veces ni con periodos
  solapados; anulada y rectificada después restan; al cobrar por partes; factura del agente con IVA e IRPF de
  su ficha y sus errores; gasto anulado desde Gastos que libera la liquidación; anular (con pago, sin
  motivo, dos veces) y renumeración.
- React `comisiones.test.tsx` (8) y clásica `comerciales.test.ts` (botón Liquidar).
