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
| Se puede cambiar el precio | Viaja con el precio resuelto (`permiteCambiar`). Los documentos aún no lo exigen: llega con las condiciones por cliente. |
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

Cada cambio queda en `CambioPrecioVenta`: qué había, qué hay, quién, cuándo y cómo se hizo (a mano, copia, modificación o fichero).

## Qué precio toca

`PreciosDeVenta` abre un `LibroPrecios` con todo lo necesario para un día y una tarifa, y responde artículo por artículo sin volver a
la base de datos. El orden:

1. La **tarifa indicada** (la del cliente), si vale ese día.
2. La **tarifa por defecto**, si vale ese día.
3. El **precio de la ficha** del artículo.

Dentro de una tarifa: el precio del artículo; si no tiene, el de su familia (antes la más cercana); si no, el de todos. Si a una
tarifa en otra divisa le falta el tipo de cambio, no se inventa un precio: el resultado lleva `faltaCambio`.

El neto por unidad base sale con 6 decimales y la línea del documento lo redondea a 4.

Lo usan la **factura** (una línea con artículo y sin precio, con la fecha y la cantidad de la línea; un precio escrito manda), el
**portal del cliente** (catálogo y pedidos) y `GET /tarifas/resolver-precio`, que es lo que piden las pantallas al elegir un artículo.
Presupuesto, pedido, albarán, ticket y factura periódica todavía piden el precio.

## Pantallas

*Ventas → Tarifas*: lista y ficha con cuatro pestañas.

- **Datos**: los de la tabla de arriba.
- **Precios**: cada línea con el precio de hoy, cuántos tramos tiene, hasta cuándo dura la oferta, cuándo cambia, el precio sin IVA de la
  unidad base, el de la ficha y el margen. «Poner precio» busca el artículo, o elige familia o todos. El diálogo enseña cómo
  queda cada precio y su margen mientras se escribe; «Cambiar precios desde hoy» copia los que valen a una lista nueva y deja los
  de antes. Se guarda al aceptar cada línea.
- **Clientes**: los que la tienen en su ficha.
- **Histórico**: los cambios de precio, por fechas.

Acciones: copiar en otra (con los precios que aún valen), dar de baja, reactivar y eliminar (si ningún cliente la tiene).

En la **ficha del artículo**, pestaña Precios, está su precio en cada tarifa y de dónde sale (suyo, de su familia, de todos o de la
ficha), con su margen, y se pone o se cambia desde ahí. La interfaz clásica abre estas mismas fichas.

## API

| Método | Ruta | Qué hace |
|--------|------|----------|
| `GET` | `/tarifas?soloActivas=` | Las tarifas, con cuántos artículos y familias tienen precio. |
| `GET` | `/tarifas/clientes` | Cuántos clientes tiene cada tarifa. |
| `GET` `PUT` `DELETE` | `/tarifas/{id}` | Una tarifa. Con clientes no se elimina (409 `tarifa.en_uso`). |
| `POST` | `/tarifas` | Alta. |
| `POST` | `/tarifas/{id}/copia` | Otra tarifa con los mismos datos y los precios que aún valen. |
| `GET` `PUT` | `/tarifas/{id}/precios` | Sus precios. El `PUT` fija los de un artículo (`productoId`), una familia (`familiaId`) o todos (ninguno). |
| `DELETE` | `/tarifas/precios/{lineaId}` | Quita una línea. |
| `GET` | `/tarifas/{id}/historico?productoId=&familiaId=&desde=&hasta=&limite=` | Los cambios de precio. |
| `GET` | `/tarifas/{id}/clientes` | Los clientes que la tienen. |
| `GET` | `/tarifas/resolver-precio?productoId=&tarifaId=&fecha=&cantidad=` | El precio que toca y de dónde sale. |
| `GET` | `/productos/{id}/tarifas` | Un artículo en todas las tarifas. |

Leer pide `producto.leer`; cambiar, `producto.gestionar`; los clientes de una tarifa, `cliente.leer`.

## Datos

Migración `TarifasCompletas`: tablas `linea_precio_venta`, `precio_venta` y `cambio_precio_venta`; pasa a ellas los precios de
`precio_tarifa` (desde siempre, con su descuento) y la elimina. El cliente guarda la suya en `cliente.tarifa_id`.
