# Tarifas de venta

Parte del módulo **Catálogo**: vender un mismo artículo a precios distintos según el cliente, la fecha y la cantidad.

## La tarifa

`Tarifa` es una lista de precios del grupo, o de una sola de sus empresas.

| Dato | Qué hace |
|------|----------|
| Nombre y código | Únicos entre las tarifas que se ven desde una empresa. Dos empresas del grupo pueden tener cada una su «PVP». |
| Por defecto | Se aplica a los clientes sin tarifa. Solo hay una; al marcar otra, la anterior deja de serlo. |
| Desde / hasta | Fuera de esas fechas no se aplica. Los dos días cuentan. |
| Divisa | Sus precios se pasan a euros con el tipo de cambio del día del documento. |
| Con IVA incluido | Al resolver el precio se le quita el IVA de venta del artículo en esa empresa. |
| Se puede cambiar el precio | Si no, los documentos de venta no admiten otro precio ni otro descuento (ver «En los documentos»). |
| La usan | Todas las empresas del grupo o una. La base de datos no enseña a las demás la que es de una. |
| De baja | No se aplica. Conserva sus precios y su histórico. |

Cambiar la divisa o el IVA de una tarifa con precios **no los convierte**: siguen siendo los mismos números. La ficha lo avisa.

## Sus precios

`LineaPrecioVenta` guarda los precios de un **artículo**, de una **familia** (con sus subfamilias) o de **todos**, y
`PrecioVenta` cada uno de ellos.

- **Cómo se pone**: un precio fijo (con descuento o sin él), o a partir del precio de la ficha del artículo: menos un %, más un %,
  o más o menos un importe. Los que parten de la ficha cambian solos cuando cambia ella.
- **Por fechas**: de las listas que valen un día manda **la que ha empezado más tarde**. Con «hasta» es una oferta: al acabar
  vuelve el precio anterior. Sin «desde», vale desde siempre.
- **Por cantidad**: dentro de la lista, el tramo mayor al que llega la cantidad de la línea.
- **En qué unidad**: la del artículo que se elija (caja, palé) y «precio por» (p. ej. 1.000 unidades). El tramo se cuenta en
  esa unidad. Si cambia la unidad en la ficha del artículo o en el maestro, la línea se adapta.

Cada cambio queda en `CambioPrecioVenta`: qué había, qué hay, quién, cuándo y cómo se hizo (a mano, copia, modificación o fichero), con el detalle:
«Coste de la ficha con un margen del 30 %, terminado en ,95» o el nombre del fichero.

## Muchos precios a la vez

### Calcular

`CalculoDeTarifa` pone precio a los artículos que ya lo tienen en la tarifa, a los que se ven en la lista filtrada, a los de una familia o a
todos los que se venden.

| Partir de | Cómo se calcula |
|-----------|-----------------|
| El precio que tienen | Porcentaje, importe o descuento. Cada tramo por cantidad, el suyo. |
| El precio de la ficha | Porcentaje o importe. |
| Otra tarifa | Porcentaje o importe. Se llevan sus tramos, su unidad y sus descuentos. |
| El precio de compra de la ficha, el coste medio del almacén o el de la última entrada | El margen objetivo de la familia de cada artículo (heredado si no lo fija la suya), un margen, un porcentaje o un importe. |

- **El margen es sobre la venta**: con un coste de 7 € y un 30 %, el precio es 10 €.
- **Redondeo**: dos decimales, múltiplos de 0,05, 0,10 o 0,50, sin decimales, o terminado en ,90, ,95 o ,99; al más cercano o siempre hacia
  arriba.
- **IVA y divisa**: el coste y la ficha se pasan a como están escritos los precios de la tarifa.
- **Fechas**: valen desde el día que se diga. Con «hasta» son una oferta y al acabar vuelven los de antes. Si hay una oferta en curso, el
  precio nuevo empieza cuando termina.
- **Variantes**: si todas parten de lo mismo, el precio se pone una vez, en su artículo. Si cada una tiene su coste, una a una.
- **Lo que no se puede calcular** (sin coste, sin margen en su familia, sin precio en la otra tarifa) se dice y se queda como está. Los
  precios que son «Ficha menos un %» no cambian con un porcentaje: ya siguen a la ficha.
- **Coste del almacén**: el de las entradas de la empresa activa. Si un artículo no ha entrado nunca, el de su ficha, y se avisa.

### Leer un fichero

`ImportacionDeTarifa` lee un Excel o un CSV con cualquier orden de columnas, aunque lleve un membrete encima. Hacen falta el código del artículo o
su código de barras, y el precio; puede traer descuento, unidad, «precio por», cantidad y divisa.

- Varias filas del mismo artículo con distinta cantidad son sus tramos.
- Un precio en otra unidad del artículo se pasa a la de la tarifa; si perdiera decimales, la tarifa pasa a la del fichero.
- Lo que no trae el fichero (el descuento) se queda como estaba, y los artículos que no vienen conservan su precio y se listan aparte.
- No valen las filas en otra divisa, sin precio, con una unidad que el artículo no tiene o repetidas.

En los dos casos se ve antes cómo queda cada precio, y no se guarda nada hasta confirmarlo. Valen también para los precios especiales de un
cliente o de un tipo de cliente, aunque todavía no tenga ninguno.

## La lista de precios

*Ventas → Precios de venta* enseña, un día, lo que cuesta cada artículo que se vende: en una tarifa, a un cliente (con su tarifa y sus precios
especiales) o a un tipo de cliente. Se abre también con «Lista de precios» desde la ficha de cada uno. De cada precio dice sus
cantidades, su descuento, lo que queda, hasta cuándo dura la oferta y de dónde sale. Lo que la tarifa no tiene sale al precio de su
ficha, igual que al vender.

- **Comparar con otro día** dice cuánto sube o baja cada uno: sirve para ver una tarifa nueva antes de que empiece.
- Se ve con IVA o sin él. De entrada, como esté puesta la tarifa; la de un cliente, sin IVA.
- Las variantes que cuestan lo mismo van en una sola línea, la de su artículo, salvo que se pida cada una en la suya.
- Se filtra por familia, por texto y por situación: con precio propio, al de la ficha, ofertas, los que suben o bajan y los que no tienen.
- **Imprimir** saca el PDF para el cliente; «Imprimir solo el precio final» quita los descuentos y deja lo que paga. **Enviar por correo** se lo
  manda; propone el correo de compras de su ficha.
- **Exportar CSV** lleva una fila por cantidad con las columnas que lee «Importar de Excel»: se cambian los precios en Excel y se vuelve a leer.

Una tarifa que todavía no ha empezado se abre en su primer día; si se pide un día en el que no vale, lo dice.

## Los cambios de precio

*Ventas → Cambios de precio* junta los precios de venta que han cambiado entre dos días en todas las tarifas, en los precios especiales y en las
fichas de los artículos: el de antes, el de ahora, cuánto cambia, desde qué día vale, quién lo cambió, cuándo y cómo (a mano, con el cálculo,
de un fichero o al copiar una tarifa).

- De entrada, los últimos 30 días. Desde el histórico de una tarifa, de un cliente o de un tipo, y desde la ficha del artículo, los de su último año.
- Se filtra por de qué es el precio, familia, quién, cómo y texto, y por lo que ha pasado: suben, bajan, nuevos, quitados y otros (cambian las
  fechas, o el de antes y el de ahora no se pueden comparar).
- Se agrupa por día, tarifa o cliente, artículo, familia o quién lo cambió. Se imprime y se exporta a CSV.
- Un precio que empieza otro día, o un tramo nuevo, dice **a cuál sustituye**: el que se aplicaba a esa cantidad ese día. Si no había ninguno, es
  nuevo.
- La variación se mide a igual cantidad: pasar de 1 € la unidad a 12,60 € la caja de 12 es un 5 % más.
- El día y la hora son los de la empresa, no los de UTC con los que se guarda.

## La tarifa de cada cliente

El cliente tiene la suya en su ficha, para todas las empresas del grupo. En la pestaña *Empresa* se le puede poner **otra solo en esa
empresa** (`condiciones_tercero_empresa.tarifa_id`); vacía, vale la de la ficha.

Desde la tarifa, pestaña *Clientes*, se pone y se quita a **varios a la vez**: se filtran por tipo, zona, comercial, población o la
tarifa que llevan, y se eligen todos los que se ven. Quitarla la quita de la ficha y de la empresa activa.

## Precios especiales

Lo acordado con un **cliente** o con un **tipo de cliente**, que se aplica antes que la tarifa. Es una `Tarifa` con dueño
(`ClienteId` o `TipoClienteId`): sus precios se ponen igual, por artículo, familia o todos, con fechas, tramos y unidad, y dejan el
mismo histórico. No sale en la lista de tarifas ni se puede asignar.

| Dato | Qué hace |
|------|----------|
| Valen en | Todas las empresas del grupo o solo la activa. Cada dueño tiene como mucho una hoja de cada clase. |
| Desde / hasta | Las fechas del acuerdo. Las de cada precio van aparte. |
| Divisa, con IVA, se puede cambiar | Como en la tarifa. |
| Sus descuentos | Se **suman** al de la tarifa, uno detrás de otro (10 % y 5 % son un 14,5 %), o lo **sustituyen**. |
| Lo acordado | Texto libre: el contrato, con quién se habló. |

Un precio fijo vale tal cual. Lo que no es un precio fijo **parte de la tarifa del cliente**, no de la ficha del artículo: «Tarifa menos 5 %»,
«Tarifa más 0,20 €». Un recargo o un importe cambian el precio y dejan el descuento de la tarifa como está.

Al eliminar un cliente se borran los suyos en todas las empresas. Un tipo de cliente con precios especiales no se puede eliminar
(origen `precio_especial` en su uso).

## Qué precio toca

`PreciosDeVenta.DeClienteAsync` abre un `LibroPrecios` con todo lo necesario para un cliente y un día, y responde artículo por artículo
sin volver a la base de datos. El orden:

1. El **precio especial del cliente**: antes el que es solo de la empresa, luego el de todas.
2. El **precio especial de su tipo de cliente**, en el mismo orden.
3. Su **tarifa** (la que tiene en la empresa; si no, la de su ficha), si vale ese día.
4. La **tarifa por defecto**, si vale ese día.
5. El **precio de la ficha** del artículo.

Dentro de cada uno: el precio del artículo; si no tiene, el de su familia (antes la más cercana); si no, el de todos. Si a una
tarifa en otra divisa le falta el tipo de cambio, no se inventa un precio: el resultado lleva `faltaCambio`.

## En los documentos

Presupuesto, pedido, factura, ticket, factura periódica y pedidos del portal ponen sus precios en un solo sitio, `LineasDeVenta`
(módulo Facturación): el que le toca al cliente el día del documento por la cantidad de la línea.

- **Una línea sin precio** lleva el suyo. El precio (6 decimales) y el descuento van por separado, para que se vea lo que se le descuenta.
- **Un precio escrito** manda, salvo que su tarifa o su precio especial no dejen cambiarlo: entonces se rechaza (400
  `precio.no_se_puede_cambiar`). Escribir el mismo no es cambiarlo.
- **Lo ya acordado se respeta**: al corregir un presupuesto valen los precios que tenía, y lo que sale de un presupuesto aceptado, de un
  pedido, de un proyecto o de una factura rectificada lleva los del documento de origen, aunque la tarifa haya cambiado.
- **Con aprobación de facturas**, la solicitud guarda los precios del día en que se pidió.
- **Periódicas**: cada línea lleva un precio fijo o, con «Según tarifa en cada emisión», el que toque cada vez.
- **El portal** no acepta precios: los pone el servidor.
- **El albarán** entrega líneas del pedido, con su precio.

Las pantallas preguntan con `POST /precios-venta` al elegir el artículo y al cambiar el cliente, la fecha o la cantidad. Debajo de cada
línea dicen de dónde sale el precio. El que se escribe a mano no se toca, y «Indicar precio» vuelve al del cliente. Las líneas sin tocar se
envían sin precio, para que lo ponga el servidor.

En el **punto de venta** se puede elegir el cliente: cambian los precios de las tarjetas y del carrito, y el ticket sale a su nombre. Antes de
cobrar se vuelven a leer; si el total ha cambiado, se enseña y no se cobra hasta confirmarlo.

## Pantallas

*Ventas → Tarifas*: lista y ficha con cuatro pestañas.

- **Datos**: los de la tabla de arriba.
- **Precios**: cada línea con el precio de hoy, cuántos tramos tiene, hasta cuándo dura la oferta, cuándo cambia, el precio sin IVA de la
  unidad base, el de la ficha y el margen. «Asignar precio» busca el artículo, o elige familia o todos. El diálogo enseña cómo
  queda cada precio y su margen mientras se escribe; «Cambiar precios desde hoy» copia los que valen a una lista nueva y deja los
  de antes. Se guarda al aceptar cada línea. «Calcular precios» e «Importar de Excel» ponen muchos a la vez.
- **Clientes**: los que la tienen y dónde (en su ficha, solo en esta empresa, o en su ficha pero aquí llevan otra). Ponérsela y quitársela
  a varios.
- **Histórico**: los cambios de precio, por fechas, con su variación.

Acciones: copiar en otra (con los precios que aún valen), dar de baja, reactivar y eliminar (si ningún cliente la tiene).

En la **ficha del cliente** y en la del **tipo de cliente**, pestaña *Precios*, están sus precios especiales: dónde valen, sus reglas, la
tabla de precios, copiar los de otro cliente o tipo (los que ya tenga se quedan como están) y el histórico. En la del cliente, «Consultar
un precio» dice cuánto le cuesta un artículo a una cantidad y un día, y por qué.

En la **ficha del artículo**, pestaña *Precios*, está su precio en cada tarifa y de dónde sale (suyo, de su familia, de todos o de la
ficha), con su margen, y debajo los clientes y tipos que tienen uno especial, suyo, por su familia o para todos los artículos. Se ponen y se cambian desde ahí. La interfaz clásica abre
estas mismas fichas.

## API

| Método | Ruta | Qué hace |
|--------|------|----------|
| `GET` | `/tarifas?soloActivas=` | Las tarifas, con cuántos artículos y familias tienen precio. |
| `GET` | `/tarifas/clientes` | Cuántos clientes tiene cada tarifa, en su ficha o en la empresa. |
| `GET` `PUT` `DELETE` | `/tarifas/{id}` | Una tarifa. Con clientes no se elimina (409 `tarifa.en_uso`). |
| `POST` | `/tarifas` | Alta. |
| `POST` | `/tarifas/{id}/copia` | Otra tarifa con los mismos datos y los precios que aún valen. |
| `GET` `PUT` | `/tarifas/{id}/precios` | Sus precios. El `PUT` fija los de un artículo (`productoId`), una familia (`familiaId`) o todos (ninguno). |
| `DELETE` | `/tarifas/precios/{lineaId}` | Quita una línea. |
| `POST` | `/tarifas/{id}/calcular` | Calcula precios en bloque: `partida`, `modo`, `valor`, `desde`, `hasta`, `lineaIds` o `familiaId`, `anadirNuevos`, `multiplo`, `menos` y `haciaArriba`. Con `previsualizar` (lo normal) no guarda. |
| `POST` | `/tarifas/{id}/importar` | Pone los precios de un fichero: `contenidoBase64`, `nombre`, `mapa` (columna de cada dato), `desde`, `hasta`, `anadirNuevos` y `previsualizar`. |
| `GET` | `/tarifas/{id}/historico?productoId=&familiaId=&desde=&hasta=&limite=` | Los cambios de precio. |
| `GET` | `/tarifas/{id}/clientes` | Los clientes que la tienen. |
| `POST` | `/tarifas/{id}/clientes` | La pone a varios: `clienteIds` y `soloEmpresa`. Responde a cuántos les ha cambiado. |
| `POST` | `/tarifas/{id}/clientes/quitar` | La quita a varios. |
| `GET` | `/tarifas/resolver-precio?productoId=&clienteId=&tarifaId=&fecha=&cantidad=` | El precio que toca y de dónde sale. Con `clienteId`, los suyos. |
| `POST` | `/precios-venta` | Lo mismo para varias líneas: `clienteId`, `fecha` y `lineas` (`productoId`, `cantidad`). |
| `GET` | `/informes/precios-venta` · `/pdf` · `/csv` | La lista de precios, su impreso y su CSV. Parámetros en [informes](informes.md#precios-de-venta-a6c2). |
| `GET` | `/informes/cambios-precio` · `/pdf` · `/csv` | Los precios que han cambiado, su impreso y su CSV. Parámetros en [informes](informes.md#cambios-de-precio-a6c2). |
| `POST` | `/informes/precios-venta/correo` | Manda el PDF: `email`, `asunto` y `cuerpo`. |
| `GET` | `/productos/{id}/tarifas` | Un artículo en todas las tarifas. |
| `GET` | `/productos/{id}/precios-especiales` | Quién tiene un precio especial para él, suyo, por su familia o para todos. |
| `GET` `PUT` | `/precios-especiales?clienteId=` o `?tipoClienteId=` | Los del grupo y los de la empresa. El `PUT` cambia sus reglas. |
| `PUT` | `/precios-especiales/precios` | Fija los de un artículo, una familia o todos. |
| `POST` | `/precios-especiales/calcular` · `/precios-especiales/importar` | Lo mismo que en una tarifa: `clienteId` o `tipoClienteId`, `soloEmpresa` y `calculo` o `fichero`. |
| `POST` | `/precios-especiales/copia` | Copia los de otro cliente (`deClienteId`) o tipo (`deTipoClienteId`). |

Un precio especial se quita con `DELETE /tarifas/precios/{lineaId}` y su histórico es `/tarifas/{id de la hoja}/historico`.

Leer pide `producto.leer`; cambiar, `producto.gestionar`; los clientes de una tarifa, `cliente.leer`, y ponérsela o quitársela,
`cliente.gestionar`.

## Datos

Migración `TarifasCompletas`: tablas `linea_precio_venta`, `precio_venta` y `cambio_precio_venta`; pasa a ellas los precios de
`precio_tarifa` (desde siempre, con su descuento) y la elimina. El cliente guarda la suya en `cliente.tarifa_id`.

Migración `PreciosEspeciales`: `tarifa.cliente_id`, `tarifa.tipo_cliente_id` y `tarifa.suma_descuentos`, con una sola hoja por dueño y
empresa. Al deshacerla se borran los precios especiales. `TarifaPorEmpresa` (Terceros) añade la tarifa a las condiciones por empresa y
`UsoPreciosEspeciales` (Organización) los tiene en cuenta al eliminar clientes y tipos.

Migración `DetalleCambioPrecio`: `cambio_precio_venta.detalle`, cómo se calculó el precio o de qué fichero salió.

Migración `SustituyeYUsuarioEnPrecios`: `cambio_precio_venta.sustituye`, si el precio anterior es el que se aplicaba hasta entonces y no el suyo;
`historico_precio.usuario_id` y `usuario`, quién cambió el precio de la ficha, y su índice por fecha. Los cambios de antes no los tienen.

Migración `PrecioLineaSeisDecimales` (Facturación): los precios de las líneas de factura, presupuesto, pedido y periódica pasan de 4 a 6
decimales, y la línea periódica guarda si va según tarifa (`segun_tarifa`). Al deshacerla se redondean a 4.
