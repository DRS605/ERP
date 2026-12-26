# Conceptos adicionales (V1c, C2)

Portes, seguro, envases, ecotasa, comisión, descuento de campaña… En ventas se ponen en el **presupuesto**, el **pedido**, el **albarán** o la **factura**, y pasan de
uno a otro; en compras, en el **pedido**. El cálculo es uno solo y está en el **núcleo** (`Comun/ConceptosAdicionales.cs`: `DatosCargo`, `CalculoCargos`); cada documento guarda
los suyos (`LineaCargoVenta` en Facturación, `ConceptoDePedido` en Compras). Esta página es la de ventas; lo propio de las compras —coste de entrada y terceros— está en
[`compras.md`](compras.md#conceptos-adicionales-del-pedido-c2).

## De una línea o de todo el documento

Cada concepto es de **todo el documento** o de **una de sus líneas** (`LineaId`; en las peticiones, `Linea`: su puesto, desde 1). Funciona igual en el presupuesto, el pedido, el
albarán, la factura y la factura periódica.

| | Todo el documento | Una línea |
|---|---|---|
| Se calcula sobre | todas las líneas | la cantidad, los kilos, los bultos o el importe de la suya |
| En línea aparte | detrás de todas, con su IVA | justo debajo de la suya, con el IVA de ella si no se indica otro |
| En el precio o en el coste | se reparte entre la mercancía | va entero a su línea |
| Suplido | sí | no (`cargo.suplido_linea`): se paga por el cliente, no por un artículo |
| Aplicación automática | sí | no: al pasarlo a una línea deja de serlo |

- **Orden.** Primero los de las líneas, en el orden de estas, y después los del documento. Un tanto por ciento del documento sobre el acumulado cuenta con ellos.
- **De un documento a otro.** Va con su línea. Del presupuesto al pedido pasan solo los de las líneas recuperadas. El de importe fijo se cobra **una vez**, con la primera factura
  que lleve su línea; los demás, según lo que se facture de ella. Al quitar la línea, se quita.
- **En la factura** es una línea más, detrás de la suya (`linea_factura.cargo_de_linea_id` y `calculo_cargo`). Va a la **cuenta** y al centro de coste de su artículo si no tiene
  cuenta propia, comisiona como él y no lleva recargo de equivalencia si él no lo lleva.
- **Abonos.** Al devolver parte de la línea se abona la misma parte de los descuentos y de los que van por kilo, unidad, bulto, palé o porcentaje. Un incremento de importe fijo se
  queda: el trabajo ya se hizo.
- En una línea que viene de un albarán con su precio, el concepto solo puede ir aparte (`cargo.linea_entregada`).
- **Impresos.** Debajo de su línea; los del documento, al pie.

## Datos de cada concepto

| Dato | Valores |
|---|---|
| **Tipo** | Incremento o descuento (`EsAbono`). El valor nunca es negativo. |
| **Cálculo** (`Calculo`) | Un importe para todo el documento, un tanto por ciento, o un tanto por **kilo**, por **unidad**, por **bulto** o por **palé**. |
| **Repercusión** (`Destino`) | En **línea aparte**, con su IVA · **incluido en el precio** de la mercancía · **solo coste interno**: el cliente no lo ve ni lo paga · **suplido**: lo pagado por cuenta del cliente. |
| **Reparto** (`Reparto`) | Un importe que entra en el precio o en el coste se reparte por **importe**, por **kilos**, por **unidades** o por **bultos**. |
| **Base** (`Base`) | Un tanto por ciento va sobre el precio **con descuento**, **sin descuento** o **acumulado**, con los conceptos anteriores. |
| **Orden** | Se aplican de arriba abajo. Solo afecta a los porcentajes sobre el acumulado. |
| **Acreedor** | El proveedor al que se lo paga la empresa: el transportista, la aseguradora, un agente… El cliente no lo ve. |
| **Cuenta contable** | La de su línea en el asiento, si va aparte o es un suplido. |
| **Justificante** | Solo en un suplido: la factura o el recibo a nombre del cliente. |
| **Comisión** | Si cuenta para la del comercial. Cuenta mientras no se diga lo contrario. |

- **Dentro del precio.** Cada línea guarda el precio que se le puso (`precioSinCargos`), el que queda (`precioUnitario`) y cuánto le suma cada uno (`cargos`). El
  IVA, el recargo, la comisión, la contabilidad y los informes salen del precio final: el cliente ve un solo precio.
- **Solo como coste.** Se suma al coste de la línea, así que baja el margen de los informes y del comercial, sin tocar lo que se cobra.
- **Aparte.** Es una línea más de la factura, con su propio IVA (y su recargo). En el albarán, el pedido y el presupuesto suma en los totales.
- **Suplido.** Va detrás de los impuestos: ni base, ni IVA, ni retención. Se suma al total. Ver [más abajo](#suplidos-v4c3).
- Lo que entra en el precio o en el coste es solo para la **mercancía** (artículos de tipo Bien): un servicio no lleva ecotasa. Si no hay ninguna, `cargo.sin_mercancia`.
- **Peso, bultos y palés.** Salen de la ficha del artículo y quedan guardados en la línea: el peso neto, las unidades por caja y las de un palé. Si falta el
  dato que hace falta, `cargo.falta_medida` dice de qué artículo; con uno de los que se aplican siempre solo se avisa y esa línea va sin él.
- En una línea aparte se cuentan **bultos y palés enteros**: los bultos de cada línea se redondean hacia arriba, y los palés, los de todo el documento. En el
  precio van en proporción exacta, para que no cambie según se entregue junto o por partes.
- El reparto cuadra al céntimo: lo que sobra del redondeo va a la última línea. El precio por unidad guarda 6 decimales.

## Acreedor, cuenta y comisión (V4c2)

Lo que un cargo tiene de puertas adentro (`DetalleCargo`). En el editor está plegado en cada uno: «Acreedor, cuenta y comisión». Pasa de un documento a otro y llega a la
factura; **no se imprime ni sale en la factura electrónica ni en el portal**. En la ficha de la factura se lee «Datos internos: Portes, para Transportes Vega, cuenta 75900001».

- **Cuenta.** De 3 a 12 dígitos, y ha de estar en el plan o colgar de una de sus cuentas (`cargo.cuenta_invalida`, `cargo.cuenta_inexistente`). Solo la tienen los que van
  aparte: lo que entra en el precio va a la cuenta de cada artículo. Sin ella mandan las reglas de contabilización, como antes. Un **abono con cuenta** va a la suya en vez
  de rebajar las de ventas; y un descuento del documento no rebaja lo que tiene cuenta propia, salvo que no haya otra cosa que rebajar.
- **Comisión.** Uno que no cuenta deja su parte fuera de la base de la comisión, vaya aparte o dentro del precio: ni la sube si es un cargo ni la baja si es un abono. Los que
  son solo coste no se miran.
- **Acreedor.** Vale en todos los destinos. Se guarda con el nombre que tenía. En un documento se admite uno de baja (puede ser de antes); al guardarlo en los de la empresa,
  no (`cargo.acreedor_de_baja`), salvo que ya lo tuviera. Un proveedor que sale en algún cargo **no se puede eliminar**.

## Suplidos (V4c3)

Lo que la empresa paga **en nombre y por cuenta del cliente** y luego le cobra tal cual: una tasa, un arancel, un visado. No es parte de la venta, así que no entra en la base
imponible (art. 78.Tres.3.º de la Ley del IVA). Para que lo sea, la factura o el recibo tiene que estar **a nombre del cliente** y hay que poder justificar lo que se pagó.

- Es siempre un **importe**, en positivo (`cargo.suplido_importe`, `cargo.suplido_abono`). No lleva IVA, recargo, IRPF ni comisión.
- Se pone en el presupuesto, el pedido, el albarán o la factura. Como todo importe fijo, se factura **una sola vez**. Se puede guardar entre los que se aplican siempre.
  Una factura necesita además alguna línea de lo suyo (`factura.sin_lineas`), y un ticket no los lleva.
- En la factura va en su tabla (`suplido_factura`) y no en las líneas. El total es `base + IVA + recargo − retención + suplidos` (`TotalSuplidos`). Se cobra con ella.
- **Impresos.** Detrás de los impuestos, «Suplido: Tasas de aduana (DUA 26ES0021)», en el idioma del documento. En la **Facturae**, en `ReimbursableExpenses`: suma en lo que
  se paga (`TotalExecutableAmount`) y no en `InvoiceTotal`. En **VeriFactu** y en el **SII** no va: ni en el importe del registro ni en el del QR. Tampoco en el **347**.
- **Contabilidad.** Va al haber de su cuenta, o de la **555** «Partidas pendientes de aplicación» si no se dice otra: es la que quedó en el debe al pagarlo, y con la factura se
  salda. Se admite cualquiera de los grupos 4 y 5 (`GET /contabilidad/cuentas-suplido`).
- **Rectificar.** Se corrige escribiendo el importe que queda, junto con algo de la venta. Si solo está mal el suplido, o falta uno, hay que hacer la factura entera otra vez
  (`rectificativa.solo_suplidos`, `rectificativa.suplido_nuevo`): por diferencias saldría una factura sin base. Al copiar una factura, vuelven.
- El informe **Conceptos por acreedor** los cuenta también.

### Conceptos por acreedor

**Conceptos por acreedor** (`/cargos-acreedor`, en Ventas › Análisis y en Compras › Análisis): lo que se le debe a cada uno entre dos fechas, para casarlo con sus facturas.
Sale de los documentos:

- Las **facturas** de esos días: la línea del que va aparte, y lo que suman a cada línea los que van en el precio (con el descuento de la línea) o en el coste.
- Los **albaranes** de esos días que aún no se han facturado, con su parte de los cargos del pedido o del presupuesto. Los de importe fijo, con el primero que quede por
  facturar. De un albarán que se cerró sin factura solo quedan los que son coste.
- Una factura anulada, o sustituida por su rectificativa, no cuenta. Una rectificativa por diferencias resta lo suyo. Una factura por un ticket (F3) no lo repite.
- Las **recepciones** de compra de esos días: su parte de los **costes de terceros** del pedido, al céntimo entre todas las recepciones y al cambio del pedido
  (`ConceptosDeTerceros`, en Compras). Los que factura el mismo proveedor no son de otro acreedor y no salen.

Se puede ver todo, las ventas facturadas, las que están sin facturar o las compras recibidas, y de ello lo pendiente o lo ya liquidado. En euros y sin IVA. Se imprime y se exporta.

#### Liquidación con la factura del acreedor (C4d)

Una línea de la **factura de compra** del acreedor puede liquidar uno o varios de estos conceptos (`linea_gasto.liquida`): los que se le deben por facturas y albaranes de venta y
por recepciones de compra. El informe enseña la factura que liquida cada uno y su importe pendiente.

- **Desde el informe**: con lo pendiente de un acreedor seleccionado, «Registrar factura» abre la factura con esas líneas. **Desde la factura nueva**: al indicar el proveedor se
  avisa de lo que tiene pendiente de los últimos doce meses, y «Recuperar pendiente» lo trae. Una línea por documento, o una por concepto con «Agrupar por concepto».
- El importe se propone con el previsto, en la moneda de la factura, y se puede cambiar: liquida el concepto **entero** aunque el acreedor cobre más o menos. En uno de compra que va al
  coste, la diferencia corrige el [coste de entrada](compras.md#coste-de-entrada-y-facturas-c4d) de su albarán.
- Un concepto solo se liquida una vez (409 `gasto.concepto_liquidado`), y solo a su acreedor (400 `gasto.concepto_desconocido`). Al anular la factura, quitar la línea o cambiar de
  proveedor vuelve a estar pendiente. Uno que en la venta es suplido llega como suplido de la factura.
- Sigue liquidado cuando el albarán de venta se factura y cuando la factura de venta se anula y se hace otra, o se sustituye por su rectificativa.

## Los que se guardan para elegirlos (V4c2)

En «Aplicación» se puede decir **«Solo a petición»** (`AMano`): no se pone solo a ningún cliente. En cualquier documento sale en «Concepto guardado», para todo el documento
o para una línea, ya con su importe, su IVA, su acreedor y su cuenta, y allí se puede cambiar. Si el documento va en otra moneda, su importe se pasa a ella.

## Los que se aplican siempre

**Ventas › Conceptos adicionales** (`/cargos-abonos`; en la interfaz clásica, Configuración › Conceptos adicionales): los que la empresa pone siempre **a todos** los clientes,
**a los de un tipo** o **a uno**. A cada cliente le llegan los tres. Se pueden desactivar. Los que van aparte llevan su concepto en otros idiomas
(`idiomas-documentos.md`). Ver también `parametros.md`.

- Los que entran en el **precio** o en el **coste** se ponen en el **primer documento** de la venta (sea presupuesto, pedido, albarán o factura). Lo que viene de
  otro documento ya los lleva y no se le vuelven a poner.
- Los que van **aparte** los pone la **factura**, una vez por factura. Los demás documentos lo avisan: «En la factura se añade además…».
- En cada documento se ven al elegir el cliente y se pueden cambiar o quitar. Al cambiar de cliente salen los del anterior.
- Cambiar uno solo vale para los documentos nuevos.
- El **portal** enseña al cliente su precio con los que entran en él, salvo los de importe fijo, que dependen de cuánto pida.
- Un **ticket** no lleva cargos ni abonos. Las facturas **periódicas** llevan los suyos, que se proponen al elegir el cliente como en una factura.

### En compras (C2)

**Compras › Conceptos adicionales** (`/conceptos-compra`): los que la empresa añade siempre a sus **pedidos de compra**, a los de **todos** los proveedores, a los de **un tipo** o
a los de **uno**, y los guardados **solo a petición**. Son otros que los de ventas (tabla `compras.concepto_defecto`, `ConceptosDeLaEmpresa`), con los destinos y los datos de
una compra: cuenta, acreedor y si se repercute en el coste de entrada. No hay suplidos.

- Se añaden a todo pedido nuevo que no indique los suyos (`Conceptos` null), también a los que genera la **reposición**. Con la lista vacía (`[]`), ninguno.
- A un proveedor sin ficha le llegan los de todos.
- Sus importes están en **euros** y se pasan a la moneda del pedido. Sin **IVA** propio, el que corresponda a ese proveedor.
- Uno que no se puede aplicar (por kilo a un artículo sin peso) no impide el pedido: se avisa y no se añade. Los que no suman nada no se guardan en él.
- Cambiar uno solo vale para los pedidos nuevos. Un proveedor o un tipo en uso no se elimina; al renombrar un tipo se renombra también en ellos.

### De un artículo o de una familia (C9b)

En ventas y en compras, uno de los que se aplican siempre se puede **limitar a un artículo o a una familia** (con sus subfamilias): «Alcance», en la pestaña Ámbito. Se combina con
el cliente o el proveedor: la ecotasa de los tomates, solo a los clientes minoristas.

- Entra en **cada línea** de esos artículos, no en el documento: uno de importe fijo se aplica una vez por línea. Sin IVA propio, el de su línea.
- Llega a los mismos sitios que los demás: presupuesto, pedido, albarán, factura, portal y periódicas; en compras, a pedidos, albaranes, reposición y peticiones adjudicadas.
- En la pantalla aparece debajo de su línea al elegir el artículo. Si se quita, no vuelve; si se cambia de artículo, de cliente o de proveedor, salen los del anterior.
- Lo que viene de otro documento ya los lleva. Al facturar se añaden solo los que van aparte.
- A una línea a la que no se le puede aplicar (sin peso, con el precio ya fijado) no se le pone. Si le falta una medida, se avisa.
- No se combina con «Solo a petición», y un suplido no se limita a ningún artículo.
- Caben **50** conceptos en todo el documento y **20** en cada línea.
- Un artículo o una familia que use alguno no se elimina. Los de una familia de baja se siguen aplicando a sus artículos.

Un documento puede pedir los de una línea sin escribirlos: `{ "linea": 2, "delArticulo": true }` entre sus conceptos los pone el servidor. Es lo que hace la pantalla si aún no los
ha podido leer.

## De un documento a otro

- Las líneas pasan con su precio ya cargado, y con cuánto es de cada cargo. Los que van aparte pasan con su cálculo.
- Los de **importe fijo** se facturan una sola vez, con la primera factura (`factura_cargos_id`). Los demás, sobre lo que se factura cada vez. Si esa
  factura se anula, la siguiente los vuelve a llevar.
- La factura de varios pedidos dice de cuál es cada uno: «Portes (pedido 25)».
- Un albarán con **algo ya facturado** no deja cambiar sus cargos (`albaranventa.cargos_facturados`): cada línea se queda con lo que ya llevaba.
- Una factura rectificativa lleva los precios que se le digan: no vuelve a poner cargos.

## En la pantalla

Los del documento van debajo de las líneas; los de una línea, debajo de ella, con «+ Concepto». «Aplicación» los pasa de un sitio a otro. Se calculan en el servidor mientras
se escribe, así que lo que se ve es lo que se guardará. Cada línea dice su precio final («Precio final 24,44 €: Ecotasa +0,50 € y Transporte +3,94 €») y lo que se suma a su coste.
En los totales, los de cada línea cuentan en la «Suma de las líneas».

En los **impresos** el cliente ve los que van aparte, uno a uno, y el precio final de la mercancía. Los que entran en el precio y los de coste no se imprimen.
Los suplidos van después de los impuestos.

## API

```
CargoComando(Concepto, Valor, CodigoIva?, Porcentaje = false, EsAbono = false, Calculo?, Destino?, Reparto?, Base?, PorDefecto = false, Cuenta?, AcreedorId?, SinComision = false, Justificante?, Linea?)
```

`Linea` es el puesto de su línea en la petición, desde 1; sin ella, es de todo el documento (`cargo.linea_inexistente` si no la hay). Al leer un documento, `lineaId` dice cuál es la suya.

`Porcentaje: true` sigue valiendo por `Calculo: "Porcentaje"`. Sin `Destino`, va aparte.

| Método | Ruta | Auth | Descripción |
|---|---|---|---|
| `GET` | `/ventas/cargos/cliente/{id}` | `factura.leer` | Los que la empresa aplica siempre a los documentos de ese cliente. |
| `GET` | `/ventas/cargos/cliente/{id}/articulos` | `factura.leer` | Los que aplica en las líneas de esos artículos (`articulo`, repetido; `divisa`, `cambio`), por artículo. |
| `GET` | `/ventas/cargos/guardados` | `factura.leer` | Los que se guardan para elegirlos (`divisa` y `cambio`, si el documento no va en euros). |
| `GET` | `/informes/cargos-acreedor` · `/pdf` | `informe.leer` | Lo que se debe a cada acreedor: `desde`, `hasta` (sin ellos, este mes), `acreedor`, `situacion` (`Todo`, `Facturado`, `SinFacturar`). |
| `GET` | `/informes/cargos-acreedor/csv` | `datos.exportar` | Lo mismo en CSV, un cargo por fila. |
| `POST` | `/ventas/cargos/calcular` | `factura.leer` | Cómo quedan las líneas, los cargos y el total de un documento sin guardarlo. |
| `GET` `POST` | `/parametros/cargos-defecto` | `empresa.ajustes` | Los que se aplican siempre. |
| `GET` `PUT` `DELETE` | `/parametros/cargos-defecto/{id}` | `empresa.ajustes` | Uno. |
| `PUT` | `/parametros/cargos-defecto/{id}/activo` | `empresa.ajustes` | Lo activa o lo desactiva (`{ activo }`). |

En `POST` de presupuesto, pedido, albarán y factura: `cargos` y `omitirCargosDefecto`. Las pantallas mandan la lista entera con `omitirCargosDefecto: true`; quien no diga
nada tiene los de siempre. En `PUT`, `cargos: null` deja los que hay y `[]` los quita.

## Persistencia

Migración `CargosEnElPrecio`: tablas `linea_cargo_presupuesto` y `linea_cargo_albaran_venta` (la del pedido ya estaba), columna `cargos` (jsonb) y medidas en las líneas de los
cuatro documentos, y cómo se calcula y a dónde va en `linea_cargo_pedido_venta` y `cargo_abono_defecto`. Los de antes quedan como estaban: aparte, con su importe o su tanto por ciento.

Migración `DetalleDeLosCargos`: `cuenta_contable`, `acreedor_id`, `acreedor_nombre` y `sin_comision` en `linea_factura`, en las tres tablas de cargos y en `cargo_abono_defecto`.
Los que van en el precio o en el coste lo llevan dentro del jsonb `cargos` de la línea, y los de una periódica en el suyo. La función que comprueba si un registro está en uso
mira también dentro de esos jsonb (migración `UsoEnListas` de Organización).

Migraciones `Suplidos` (Facturación: tabla `suplido_factura`, `total_suplidos` y `suplidos_divisa` en la factura, `justificante` en las tablas de cargos) y `SuplidosDelDocumento`
(Contabilidad: `suplidos` en `documento_pendiente`).

Migraciones `ConceptosPorArticulo` (Facturación y Compras): `producto_id` y `familia_id` en `facturacion.cargo_abono_defecto` y `compras.concepto_defecto`.

Migración `ConceptosPorLinea`: `linea_id` y `cobrado_en_id` (la factura que cobró uno de importe fijo de una línea) en las tablas de cargos del presupuesto, el pedido y el albarán, y `cargo_de_linea_id` y `calculo_cargo` en `linea_factura`. Los de antes son de
todo el documento.

## Tests

- **Unitarios** (`CalculoCargosTests`): cada cálculo, cada reparto, el céntimo que sobra, tantos por ciento encadenados, abonos, bultos y palés enteros, servicios, medidas que faltan.
- **Integración** (`CargosEnElPrecioTests`): presupuesto → pedido → albarán en dos entregas → factura al céntimo, coste y margen, los de siempre en el primer documento y los
  de aparte en la factura, fijos una sola vez, albarán con algo facturado, lo que se ve antes de guardar y lo que queda después. También `CargosDefectoTests` y
  `CargosPedidoVentaTests`.
- **Acreedor, cuenta y comisión**: `DetalleDeCargosTests`, `AsientoDocumentoTests` e `ImpresoCargosAcreedorTests` (unitarios) y `DetalleDeCargosEndpointsTests` (integración: del pedido
  a la factura, el asiento, la comisión, el informe, lo que no ve el cliente, rectificativas y anuladas, los guardados y el proveedor en uso).
- **Suplidos**: `SuplidosTests`, `AsientoDocumentoTests` (unitarios) y `SuplidosEndpointsTests` (integración: del presupuesto a la factura, impuestos, asiento, 347, VeriFactu,
  Facturae, impreso en otro idioma, copia y rectificativas).
- **Por línea**: `ConceptosPorLineaTests` y `CalculoCargosTests` (unitarios) y `ConceptosPorLineaEndpointsTests` (integración: del presupuesto a dos facturas, impresos, IVA, comisión,
  asiento, abonos, periódicas y albaranes en bloque).
- **React** (`cargos-venta.test.tsx`, `cargos-acreedor.test.tsx`) y clásica (`impuestosEmpresa.test.ts`).

## Para más adelante

En **Compras**, anotar un pago hecho por cuenta de un cliente (con su cargo a la 555) y proponerlo al facturarle, la liquidación de lo que se debe a cada acreedor contra su factura, y
repartir en el coste de la mercancía los portes y gastos que llegan después que ella (los del pedido ya se reparten: C2).
