# Tarifas / listas de precios

Extensión del módulo **Catálogo** que permite vender un mismo producto a precios distintos según el
cliente, en lugar de con un único precio de venta. Es una pieza general de cualquier ERP comercial
(Hispatec la resuelve con sus tablas de tarifas y precios); aquí se implementa de forma propia y simple.

## Conceptos

- **Tarifa** (`Tarifa`): una **lista de precios** del grupo. Tiene nombre (único por grupo), código corto
  opcional (único por grupo), un periodo de **vigencia** opcional (`FechaInicio`/`FechaFin`, inclusive),
  estado activo y la marca **por defecto**. Solo una tarifa puede ser la de por defecto: al marcar una,
  se desmarca la anterior.
- **Precio de tarifa** (`PrecioTarifa`): el precio de un producto dentro de una tarifa, con un
  **descuento** opcional (0–100 %). El **precio neto** es el precio tras aplicar el descuento. Precio y
  neto llevan 4 decimales: es un precio unitario, y el importe de la línea del documento se redondea a 2.
  Un producto
  aparece como mucho una vez por tarifa (índice único `tarifa_id` + `producto_id`); fijar dos veces el
  mismo producto actualiza la línea en lugar de duplicarla.
- **Asignación al cliente**: la ficha de cliente guarda `TarifaId` (desplegable «Tarifa» con las tarifas
  activas). Null = sin tarifa propia.

## Resolución del precio de venta

`ResolverPrecioVenta` calcula el precio de un producto para una fecha dada siguiendo esta prioridad:

1. **Tarifa indicada** (p. ej. la del cliente), si está **vigente** en la fecha y tiene línea para el
   producto → su precio neto (origen `Tarifa`).
2. **Tarifa por defecto** del grupo, si está vigente y tiene línea → su precio neto (origen
   `TarifaDefecto`).
3. En último término, el **precio de catálogo** del producto (`PrecioUnitario`, origen `Catalogo`).

### Aplicación en las líneas de venta

Al **emitir una factura**, una línea con **artículo y sin precio** se resuelve por el puerto
`IResolverPrecioTarifa` (publicado por Catálogo y consumido por Facturación) siguiendo la **misma
prioridad** de arriba: primero la **tarifa del cliente** (si está vigente y tiene el artículo), después
la **tarifa por defecto** del grupo (si está vigente y tiene el artículo) y, en último término, el
**precio de catálogo**. Así, un cliente sin tarifa propia —o cuya tarifa no incluye ese artículo— se
factura con la tarifa por defecto si la hay. Un **precio explícito** en la línea siempre manda.

En la **interfaz** de factura, cada línea tiene un selector de artículo: al elegirlo se traen su
descripción, su IVA y el **precio resuelto por la tarifa del cliente** (vía `resolver-precio`), que
después se puede ajustar a mano. Así, vender a un cliente «Mayorista» aplica sus precios sin teclearlos.

## Pantalla

*Condiciones comerciales → Tarifas / listas de precios*: alta/edición/baja de tarifas y, dentro de cada
una, gestión de sus líneas de precio (añadir un producto con su precio y descuento, ver el neto, quitarlo).

## API

- `GET /tarifas?soloActivas=` — lista las tarifas (con el nº de líneas de cada una).
- `POST /tarifas`, `PUT /tarifas/{id}`, `DELETE /tarifas/{id}`.
- `GET /tarifas/{id}/precios` — líneas de precio de la tarifa (con nombre del producto y precio neto).
- `PUT /tarifas/{id}/precios` — fija (crea o actualiza) el precio de un producto `{ productoId, precio, descuentoPorcentaje }`.
- `DELETE /tarifas/precios/{precioId}` — quita un producto de la tarifa.
- `GET /tarifas/resolver-precio?productoId=&tarifaId=&fecha=` — precio de venta resuelto y su origen.

Migraciones: `Tarifas` (tablas `tarifa` y `precio_tarifa`, en el esquema de Catálogo) y `ClienteTarifa`
(columna `cliente.tarifa_id`).
