# Cargos y abonos de venta (V1c)

Portes, seguro, envases, ecotasa, comisión, descuento de campaña… Se ponen en el **presupuesto**, el **pedido**, el **albarán** o la **factura**, y pasan de
uno a otro. Viven en **Facturación** (`Dominio/CargosVenta.cs`: `DatosCargo`, `LineaCargoVenta`, `CalculoCargos`).

## Qué se dice de cada uno

| Dato | Valores |
|---|---|
| Suma o resta | Cargo o abono (`EsAbono`). El valor nunca es negativo. |
| Cómo se calcula (`Calculo`) | Un importe para todo el documento, un tanto por ciento, o un tanto por **kilo**, por **unidad**, por **bulto** o por **palé**. |
| **A dónde va** (`Destino`) | En una línea **aparte**, con su IVA · **dentro del precio** de la mercancía · **solo como coste**: el cliente no lo ve ni lo paga. |
| Reparto (`Reparto`) | Un importe que entra en el precio o en el coste se reparte por **importe**, por **kilos**, por **unidades** o por **bultos**. |
| Base (`Base`) | Un tanto por ciento va sobre el precio **con descuento**, **sin descuento** o **con los cargos anteriores** encima. |
| Orden | Se aplican de arriba abajo. Solo importa en los tantos por ciento sobre los cargos anteriores. |

- **Dentro del precio.** Cada línea guarda el precio que se le puso (`precioSinCargos`), el que queda (`precioUnitario`) y cuánto le suma cada uno (`cargos`). El
  IVA, el recargo, la comisión, la contabilidad y los informes salen del precio final: el cliente ve un solo precio.
- **Solo como coste.** Se suma al coste de la línea, así que baja el margen de los informes y del comercial, sin tocar lo que se cobra.
- **Aparte.** Es una línea más de la factura, con su propio IVA (y su recargo). En el albarán, el pedido y el presupuesto suma en los totales.
- Lo que entra en el precio o en el coste es solo para la **mercancía** (artículos de tipo Bien): un servicio no lleva ecotasa. Si no hay ninguna, `cargo.sin_mercancia`.
- **Peso, bultos y palés.** Salen de la ficha del artículo y quedan guardados en la línea: el peso neto, las unidades por caja y las de un palé. Si falta el
  dato que hace falta, `cargo.falta_medida` dice de qué artículo; con uno de los que se aplican siempre solo se avisa y esa línea va sin él.
- En una línea aparte se cuentan **bultos y palés enteros**: los bultos de cada línea se redondean hacia arriba, y los palés, los de todo el documento. En el
  precio van en proporción exacta, para que no cambie según se entregue junto o por partes.
- El reparto cuadra al céntimo: lo que sobra del redondeo va a la última línea. El precio por unidad guarda 6 decimales.

## Los que se aplican siempre

**Ventas › Cargos y abonos** (`/cargos-abonos`; en la interfaz clásica, Configuración › Cargos y abonos): los que la empresa pone siempre **a todos** los clientes,
**a los de un tipo** o **a uno**. A cada cliente le llegan los tres. Se pueden desactivar. Los que van aparte llevan su concepto en otros idiomas
(`idiomas-documentos.md`). Ver también `parametros.md`.

- Los que entran en el **precio** o en el **coste** se ponen en el **primer documento** de la venta (sea presupuesto, pedido, albarán o factura). Lo que viene de
  otro documento ya los lleva y no se le vuelven a poner.
- Los que van **aparte** los pone la **factura**, una vez por factura. Los demás documentos lo avisan: «En la factura se añade además…».
- En cada documento se ven al elegir el cliente y se pueden cambiar o quitar. Al cambiar de cliente salen los del anterior.
- Cambiar uno solo vale para los documentos nuevos.
- El **portal** enseña al cliente su precio con los que entran en él, salvo los de importe fijo, que dependen de cuánto pida.
- Un **ticket** no lleva cargos ni abonos. Las facturas **periódicas** llevan los suyos, que se proponen al elegir el cliente como en una factura.

## De un documento a otro

- Las líneas pasan con su precio ya cargado, y con cuánto es de cada cargo. Los que van aparte pasan con su cálculo.
- Los de **importe fijo** se facturan una sola vez, con la primera factura (`factura_cargos_id`). Los demás, sobre lo que se factura cada vez. Si esa
  factura se anula, la siguiente los vuelve a llevar.
- La factura de varios pedidos dice de cuál es cada uno: «Portes (pedido 25)».
- Un albarán con **algo ya facturado** no deja cambiar sus cargos (`albaranventa.cargos_facturados`): cada línea se queda con lo que ya llevaba.
- Una factura rectificativa lleva los precios que se le digan: no vuelve a poner cargos.

## En la pantalla

El editor de líneas los enseña debajo: cuánto es cada uno, a dónde va y lo que suma. Se calculan en el servidor mientras se escribe, así que lo que se ve es lo que se
guardará. Cada línea dice en cuánto se queda («Queda en 24,44 € con Ecotasa +0,50 € y Transporte +3,94 €») y lo que se suma a su coste.

En los **impresos** el cliente ve los que van aparte, uno a uno, y el precio final de la mercancía. Los que entran en el precio y los de coste no se imprimen.

## API

```
CargoComando(Concepto, Valor, CodigoIva?, Porcentaje = false, EsAbono = false, Calculo?, Destino?, Reparto?, Base?, PorDefecto = false)
```

`Porcentaje: true` sigue valiendo por `Calculo: "Porcentaje"`. Sin `Destino`, va aparte.

| Método | Ruta | Auth | Descripción |
|---|---|---|---|
| `GET` | `/ventas/cargos/cliente/{id}` | `factura.leer` | Los que la empresa aplica siempre a ese cliente. |
| `POST` | `/ventas/cargos/calcular` | `factura.leer` | Cómo quedan las líneas, los cargos y el total de un documento sin guardarlo. |
| `GET` `POST` | `/parametros/cargos-defecto` | `empresa.ajustes` | Los que se aplican siempre. |
| `GET` `PUT` `DELETE` | `/parametros/cargos-defecto/{id}` | `empresa.ajustes` | Uno. |
| `PUT` | `/parametros/cargos-defecto/{id}/activo` | `empresa.ajustes` | Lo activa o lo desactiva (`{ activo }`). |

En `POST` de presupuesto, pedido, albarán y factura: `cargos` y `omitirCargosDefecto`. Las pantallas mandan la lista entera con `omitirCargosDefecto: true`; quien no diga
nada tiene los de siempre. En `PUT`, `cargos: null` deja los que hay y `[]` los quita.

## Persistencia

Migración `CargosEnElPrecio`: tablas `linea_cargo_presupuesto` y `linea_cargo_albaran_venta` (la del pedido ya estaba), columna `cargos` (jsonb) y medidas en las líneas de los
cuatro documentos, y cómo se calcula y a dónde va en `linea_cargo_pedido_venta` y `cargo_abono_defecto`. Los de antes quedan como estaban: aparte, con su importe o su tanto por ciento.

## Tests

- **Unitarios** (`CalculoCargosTests`): cada cálculo, cada reparto, el céntimo que sobra, tantos por ciento encadenados, abonos, bultos y palés enteros, servicios, medidas que faltan.
- **Integración** (`CargosEnElPrecioTests`): presupuesto → pedido → albarán en dos entregas → factura al céntimo, coste y margen, los de siempre en el primer documento y los
  de aparte en la factura, fijos una sola vez, albarán con algo facturado, lo que se ve antes de guardar y lo que queda después. También `CargosDefectoTests` y
  `CargosPedidoVentaTests`.
- **React** (`cargos-venta.test.tsx`) y clásica (`impuestosEmpresa.test.ts`).

## Para más adelante

Cuenta contable y acreedor de cada cargo (transportista, asegurador), suplidos, si cuenta para la comisión y plantillas de cargos (V4). En **Compras**, los
portes y gastos de una compra repartidos en el coste de la mercancía.
