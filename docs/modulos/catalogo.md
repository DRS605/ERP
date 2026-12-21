# Módulo Catálogo

Gestión de **productos y servicios** y catálogo de **impuestos (IVA)**.

## Impuestos

Los tipos de IVA españoles (21 %, 10 %, 4 %, 0 %) se modelan como **catálogo de código**
(`AlxorCore.Nucleo.Comun.Impuesto`), no como datos editables: son tipos nacionales y estables. Las
facturas guardarán una **copia del porcentaje** aplicado, de modo que un cambio futuro de tipos no
altere las facturas ya emitidas. `GET /impuestos` los expone.

## Productos

`Producto` { **Referencia** (el código: obligatorio y único en el grupo), Nombre, **Clase**, Tipo (Bien/Servicio),
DescripcionCorta (40), Descripcion (comercial), Alias, Observaciones (internas), **SeVende**, **SeCompra**,
TieneImagen, **PrecioUnitario** (venta), **PrecioCompra** (coste, para el margen; 0 si no aplica); los dos con **4 decimales**, CodigoIva por defecto (validado contra el
catálogo), Unidad, **ProveedorHabitualId** (proveedor habitual del artículo; referencia opcional a
Terceros), **FamiliaId** (familia/categoría opcional del artículo, ver más abajo; usada por las reglas
de contabilización para elegir la cuenta de ingreso/gasto), ActividadNegocioId, Activo }. El catálogo es del **grupo**: lo
comparten sus empresas (RLS por grupo); las existencias son de cada empresa.

### Código, clase y usos

- **Código**: hasta 40 caracteres, único en el grupo sin distinguir mayúsculas (`ux_producto_grupo_codigo`). Si no se
  escribe, toma el siguiente número libre (`GET /productos/siguiente-codigo`); una variante, el del padre con un número
  (`CAM-0001`). Repetido → 409 `producto.codigo_duplicado`. La migración `ArticuloIdentificacion` numeró los artículos
  sin código y distinguió los repetidos con un sufijo (`-2`, `-3`…) en los más recientes.
- **Clase** (`ClaseArticulo`): Mercaderia, ProductoTerminado, Semielaborado, MateriaPrima, Envase, Servicio, Otros. La
  naturaleza fiscal (`Tipo`) sale de ella: solo el servicio es prestación de servicios.
- **Usos**: un artículo que no se vende no se ofrece en presupuestos, pedidos de venta, facturas, facturas recurrentes ni
  tickets; uno que no se compra, en pedidos de compra. La API también lo comprueba al crear el documento
  (`ArticuloEnDocumento`), igual que con los artículos de baja. No se comprueba al convertir un presupuesto en pedido, al
  facturar un pedido ya hecho ni en las rectificativas: lo pedido se puede terminar.
- **Imagen**: PNG, JPEG o WebP de hasta 1 MB, en la tabla aparte `imagen_articulo`, para que las listas no la carguen.
- **Baja y borrado**: la baja lo saca de los documentos nuevos y conserva su histórico; se puede reactivar. Eliminar solo
  borra lo que no se ha usado en ninguna empresa del grupo (`ComprobadorUso`); si no, 409 `producto.en_uso`.

### Ficha y lista

La ficha React (`FichaArticulo`) es la única, también en la interfaz clásica, que la abre en su marco
(`/app/ficha/articulo/{id|nuevo}[?copia={id}]`). Pestañas: Datos (con imagen), Precios (margen, PVP con IVA, histórico),
Unidades y logística, Almacén (no en los servicios), Proveedores, Composición, Variantes, Datos adicionales y Notas.
**Duplicar** abre un alta con todo lo del original menos su código, su código de barras, su imagen y sus datos adicionales.
La lista busca por código, nombre, alias, descripción corta y código de barras, y filtra por uso, familia, clase y bajas.

El **Tipo** decide si una venta del artículo lleva recargo de equivalencia (solo los bienes; ver
`facturacion.md`). La importación CSV toma
«Bien» salvo que la columna `tipo` diga «servicio». La migración `ArticulosFisicosComoBien` reclasificó
como bien los artículos que la interfaz clásica había guardado como servicio y tienen rasgos de
mercancía (control de stock, lote o serie, peso, código Intrastat o de barras, movimientos de stock).

Al añadir un producto a una factura se prerrellenan su precio de venta, su IVA y también su
**precio de compra**, que la factura **congela por línea** (`coste_unitario`) para que el margen del
informe de beneficio sea fiel aunque el coste cambie después.

## Familias (árbol de subfamilias)

Las familias clasifican los artículos y se organizan en **árbol**: cada `Familia` puede colgar de una
familia padre (`PadreId`), lo que permite crear **subfamilias** con la profundidad que haga falta
(p. ej. «Alimentación › Bebidas › Refrescos»). Las familias raíz no tienen padre. Es un **catálogo
normalizado** que sustituye al antiguo texto libre del artículo: evita erratas («Servicios» vs
«servicios») y da un vocabulario reutilizable.

`Familia` { Nombre, **Codigo** (corto, opcional), **PadreId** (null = raíz), Activo }. Multiempresa
(RLS por empresa). Invariantes: nombre obligatorio; una familia **no puede ser su propio padre** ni
colgar de una de sus **descendientes** (se detecta el ciclo comparando ascendencias); no se puede
**eliminar** una familia con subfamilias o con artículos (se protege el borrado; en su lugar se puede
**desactivar**). El árbol se recorre en memoria para calcular la **ruta completa** («A › B › C») y el
**nivel** de cada familia, y para servir el árbol anidado.

El artículo se enlaza a una familia por `FamiliaId`. Para no romper las **reglas de contabilización**
(que casan por *nombre* de familia), el texto `Producto.Familia` se mantiene **sincronizado** con el
nombre de la familia enlazada; si el artículo no tiene familia enlazada, ese texto queda como valor
libre (compatibilidad con importaciones antiguas). Al asignar una familia se valida que exista y esté
activa.

Endpoints: `GET /familias` (lista plana con ruta y nivel), `GET /familias/arbol` (árbol anidado),
`POST /familias`, `PUT /familias/{id}` (renombrar, recolocar bajo otro padre, activar/desactivar) y
`DELETE /familias/{id}` (solo hojas sin artículos). La gestión se hace desde **Artículos → Familias**;
el formulario de artículo ofrece la familia en un desplegable jerárquico.

### Unidades y envases

El artículo tiene una **unidad base** (`Unidad`) —la unidad canónica en la que se guardan las
existencias y se expresan los precios— y, opcionalmente, una **unidad de compra** y una **unidad de
venta** distintas, cada una con su **factor de conversión** (cuántas unidades base contiene):

- `UnidadCompra` + `FactorCompra` (p. ej. *caja* = 12 ud): se compra en cajas pero el stock se lleva
  en unidades.
- `UnidadVenta` + `FactorVenta` (p. ej. *garrafa* = 5 l): se compra a granel y se vende en envases, o
  al revés (envases que se venden partidos).

Los factores deben ser **> 0** (por defecto 1 = misma unidad que la base). El dominio ofrece las
conversiones puras `CompraABase(q)` y `VentaABase(q)` y los precios derivados
`PrecioCompraPorUnidadCompra` y `PrecioVentaPorUnidadVenta`. **Todo lo demás del sistema opera en
unidad base** (inventario, facturación y —a futuro— producción), y la conversión se hace solo en los
bordes: p. ej. al **recibir un pedido de compra**, la cantidad recibida (en unidad de compra) se
convierte a unidades base antes de dar entrada al almacén. Así el stock y el consumo de producción
son siempre inequívocos.

### Trazabilidad: lote o número de serie

El artículo declara su **modo de seguimiento** (`Seguimiento`): `Ninguno` (por defecto), `Lote`
(varias unidades comparten un código de lote; útil para caducidades o control sanitario) o `Serie`
(cada unidad es única). `RequiereLoteOSerie` indica si sus movimientos de stock deben llevar lote.
El seguimiento vive en el artículo; la trazabilidad efectiva (existencias y movimientos por lote) la
lleva el módulo **Inventario**. Al **recibir un pedido**, la UI exige el lote/nº de serie de las
líneas trazadas y lo propaga a la entrada de almacén.

### Artículos compuestos (lista de materiales)

Un artículo puede ser **compuesto** (`EsCompuesto`): se fabrica a partir de otros mediante una
**lista de materiales** (`Componentes`), donde cada componente es otro artículo con una cantidad (en
la unidad base del componente) por unidad del compuesto. Reglas: al menos un componente, cantidades
`> 0`, sin autorreferencia ni componentes repetidos, ni composiciones circulares a cualquier nivel
(`composicion.circular`). El dominio ofrece `Explosionar(cantidad)` (qué y
cuánto hace falta para fabricar N unidades) y las consultas calculan el **escandallo** (coste
agregado = Σ coste_componente × cantidad). Se edita en la pestaña Composición de la ficha. El módulo **Inventario** ya la usa en el **montaje** (`/inventario/montaje`), que
consume los componentes del almacén y da entrada del artículo compuesto de forma atómica.

### Variantes de artículo

Un artículo puede tener **variantes** (talla, color, sabor…). Cada variante es **un artículo real**
(su propio SKU): hereda del padre el tipo, IVA, unidad, factores y seguimiento, y tiene su propia
**referencia**, **precio** y **stock**. El padre queda marcado como **plantilla** (`EsPlantilla`) y
la variante guarda `ProductoPadreId` + sus **atributos** (`Atributos`: eje → valor, p. ej.
Talla=M, Color=Rojo); `ResumenVariante` los muestra («M · Rojo»). No se permiten variantes de una
variante. `POST /productos/{id}/variantes` crea una variante y `GET /productos/{id}/variantes` las
lista. Como cada variante es un artículo normal, funcionan sobre ella —sin nada extra— el stock, los
lotes/series, la composición y las unidades; producción podrá fabricar variantes igual que cualquier
artículo.

## Histórico de precios

Cada alta de producto y cada **cambio de precio** (de venta o de compra) añade una fila a
`historico_precio` { ProductoId, PrecioVenta, PrecioCompra, RegistradoEn } (RLS por empresa,
solo-inserción). Permite ver la **evolución de precios** de un artículo en el tiempo.
`GET /productos/{id}/precios` la expone (más reciente primero).

## Stock (existencias)

Un producto puede llevar **control de stock** (`ControlarStock`). Los servicios normalmente no; una
tienda sí. **Hay un solo libro de existencias: el del módulo Inventario** (por almacén, ubicación y
lote). Catálogo no guarda stock propio: el `Stock` de la ficha es la suma de las existencias del
artículo en todos los almacenes de la empresa, leída por el puerto `ILibroExistencias` (lo implementa
Inventario).

- **Movimientos desde la ficha** (`POST /productos/{id}/stock`): `Entrada` (compra/reposición),
  `Salida` (merma, rotura) y `Ajuste` (fija el total al valor contado). Se registran en el **almacén por
  defecto** de la empresa: el primero activo por código; si la empresa no tiene ninguno se crea
  «Almacén general» (código `GEN-` + 6 primeros caracteres del id de la empresa). La salida reparte por
  FEFO entre ubicaciones y lotes.
- **Stock inicial**: al crear el artículo con `StockInicial > 0` se registra una `Entrada` «Stock
  inicial» en el almacén por defecto.
- **Histórico** (`GET /productos/{id}/stock`): los movimientos del inventario (sin los traspasos, que no
  cambian el total), más recientes primero, con el stock resultante tras cada uno.
- **Venta**: al emitir una **factura** o un **ticket**, Facturación llama al puerto `IStockVentas`
  (también lo implementa Inventario), que saca por FEFO del almacén del documento —o del almacén por
  defecto— la parte de cada línea **no entregada ya con albarán**. La venta nunca se bloquea por falta
  de stock: si no llega, la existencia queda en negativo y el descuadre se ve en el inventario.
- Las tablas `catalogo.existencia_simple` y `catalogo.movimiento_stock` quedan como **archivo** del
  libro anterior: ya no se escriben. La migración `UnificarLibroExistencias` (Inventario) trasladó su
  contenido (ver [Inventario](inventario.md#un-solo-libro-de-existencias)).

## Reposición inteligente (punto de pedido)

Cada artículo con control de stock guarda cuatro niveles de reposición (`PUT /productos/{id}/niveles-stock`):
`StockMinimo`, `StockMaximo`, `PlazoEntregaDias` (lead time del proveedor) y `StockSeguridad` (colchón).

`GET /productos/reposicion` no se queda en el mínimo clásico: calcula un **punto de pedido** por consumo real.

- **Consumo medio diario**: suma las unidades vendidas del artículo en los últimos 90 días (líneas de
  factura emitida, puerto `IConsultaFacturas` de Facturación) y las divide entre 90.
- **Punto de pedido** = `consumo_medio × PlazoEntregaDias + StockSeguridad`. Si el artículo no tiene esos
  datos (ambos a 0), se cae al `StockMinimo` clásico — **compatibilidad hacia atrás**.
- Un artículo entra en la lista cuando su umbral es > 0 y `Stock ≤ umbral`.
- **Cantidad sugerida** = `max(StockMaximo, StockMinimo, punto_de_pedido) − Stock` (nunca negativa).
- **Cobertura** (días) = `Stock / consumo_medio`: cuántos días aguanta el stock al ritmo de venta actual.
  La lista se ordena por cobertura ascendente (lo más urgente primero).

Así se pide **cuándo** y **cuánto** según la demanda, no por un mínimo fijo que se queda corto o sobra.

### Multiproveedor

Un artículo puede comprarse a **varios proveedores**, cada uno con su propio precio, plazo de entrega,
referencia en su catálogo y un indicador de **preferente** (`PUT /productos/{id}/proveedores`). Es una
colección hija del artículo (`proveedor_articulo`, único por artículo+proveedor); el `ProveedorHabitualId`
de la ficha se mantiene como respaldo.

La reposición añade un **proveedor recomendado** por fila: el mejor del multiproveedor según `criterio`
(`precio` = el más barato, por defecto; `plazo` = el más rápido). A igualdad, gana el preferente. Si el
artículo no tiene proveedores alternativos, se recomienda el proveedor habitual de la ficha. El botón de
pedido usa ese proveedor y su precio, de modo que se encarga a quien más conviene sin mirarlo a mano.

## API

| Método | Ruta | Auth | Descripción |
|---|---|---|---|
| `GET` | `/impuestos` | JWT | Tipos de IVA disponibles. |
| `GET` | `/productos` | JWT + empresa | Lista de productos activos. |
| `GET` | `/productos/buscar` | JWT + empresa | Búsqueda paginada: `texto` (nombre, código, alias, descripción corta o código de barras), `familiaId`, `clase`, `uso` (`Venta`\|`Compra`), `incluirInactivos`, `pagina`, `tamanoPagina`. |
| `GET` | `/productos/{id}` | JWT + empresa | Obtiene un producto. |
| `GET` | `/productos/{id}/precios` | JWT + empresa | Histórico de precios del producto. |
| `POST` | `/productos` | permiso `producto.gestionar` | Crea un producto. **201** |
| `PUT` | `/productos/{id}` | permiso `producto.gestionar` | Actualiza un producto. |
| `GET` | `/productos/siguiente-codigo` | JWT + empresa | Código que tomaría un alta sin código (`prefijo` opcional). |
| `POST` | `/productos/{id}/baja` · `/reactivar` | permiso `producto.gestionar` | Da de baja o reactiva. |
| `DELETE` | `/productos/{id}` | permiso `producto.gestionar` | Elimina si no se ha usado; si no, **409** `producto.en_uso`. |
| `GET` · `PUT` · `DELETE` | `/productos/{id}/imagen` | JWT + empresa · permiso `producto.gestionar` | Imagen del artículo (`PUT` con `base64`). |
| `GET` · `PUT` | `/productos/{id}/composicion` | JWT + empresa · permiso `producto.gestionar` | Lista de materiales y escandallo. |
| `GET` · `POST` | `/productos/{id}/variantes` | JWT + empresa · permiso `producto.gestionar` | Variantes del artículo. |
| `GET` | `/productos/{id}/stock` | JWT + empresa | Histórico de movimientos de stock. |
| `POST` | `/productos/{id}/stock` | permiso `producto.gestionar` | Registra un movimiento de stock. |
| `PUT` | `/productos/{id}/niveles-stock` | permiso `producto.gestionar` | Fija niveles de reposición: mínimo, máximo, plazo de entrega y stock de seguridad. **204** |
| `PUT` | `/productos/{id}/proveedores` | permiso `producto.gestionar` | Fija los proveedores del artículo (multiproveedor). **204** |
| `GET` | `/productos/reposicion` | JWT + empresa | Artículos a reponer con punto de pedido, consumo medio, cobertura y proveedor recomendado (`criterio=precio\|plazo`). |
| `GET` | `/familias` | JWT + empresa | Familias en plano (con ruta completa y nivel). |
| `GET` | `/familias/arbol` | JWT + empresa | Árbol de familias (subfamilias anidadas). |
| `POST` | `/familias` | permiso `producto.gestionar` | Crea una familia o subfamilia. **201** |
| `PUT` | `/familias/{id}` | permiso `producto.gestionar` | Renombra, recoloca o (des)activa una familia. |
| `DELETE` | `/familias/{id}` | permiso `producto.gestionar` | Elimina una familia hoja sin artículos. **204** |

La importación CSV admite una columna opcional de **precio de compra** (`precio compra`, `coste`,
`compra`).

## Persistencia

Esquema **`catalogo`**, tablas `producto`, `familia` e `historico_precio` (más `imagen_articulo`, y `existencia_simple` y
`movimiento_stock`, archivo de solo lectura). El repositorio ofrece escritura (`IRepositorioProductos`,
`IRepositorioFamilias`, `IRepositorioHistoricoPrecios`) y consultas (`IConsultaProductos`,
`IConsultaFamilias`, `IConsultaHistoricoPrecios`), que consumen **Facturación** e **Informes**. El stock
se lee y se escribe por el puerto `ILibroExistencias`, que implementa Inventario.

## Tests

- **Unitarios**: catálogo de IVA y validaciones de `Producto` (nombre, precio, precio de compra, IVA);
  dominio de `Familia` (nombre, no ser su propio padre, recolocar, activar/desactivar) y utilidades del
  árbol (ruta completa, nivel, detección de ancestros para evitar ciclos).
- **Integración**: listar impuestos, CRUD de productos, histórico de precios (alta + cambios),
  aislamiento por empresa; familias (subfamilias con ruta, árbol anidado, veto de ciclos, asignación a
  artículo con sincronización del texto, y protección de borrado con subfamilias/artículos).

## Tipos impositivos (IVA versionado por centro y fecha)

El **tipo de IVA** (`TipoIva`) es la cabecera: código, clase, exento/IGIC/ISP, mención. El
**tipo impositivo** (`TipoImpositivo`) es la **serie histórica** del porcentaje: el 21 % no es un
número fijo sino «21 % desde 01/09/2012». Cada línea guarda:

- `FechaAplicacion` (desde cuándo rige) y `CentroId` (null = general; permite IGIC en Canarias por
  centro). Varias líneas por centro/fecha mediante `Orden`.
- `PorcentajeIva`, `PorcentajeRecargo`.
- `Territorio` (península/Canarias/Ceuta-Melilla/intracomunitario/extracomunitario), `Regimen`
  (general, recargo de equivalencia, REAGP, criterio de caja, simplificado, especial) y `Libro`
  (repercutido = emitidas / soportado = recibidas).
- `EsDeducible` (prorrata del soportado), `EsOperacionAsimilada`.
- Cuentas contables `CuentaIva`, `CuentaRecargo`, `CuentaGastosIngresos` (opcionales; las usará
  Contabilidad para el asiento automático).

**Resolución del vigente**: dado un tipo de IVA, un centro y una fecha, se toma el de mayor
`FechaAplicacion ≤ fecha`, prefiriendo el específico del centro sobre el general. Es lo que usan
Facturación y Contabilidad para el porcentaje y las cuentas correctos, incluido al **refacturar**
operaciones antiguas (toman el tipo que regía entonces).

### API

- `GET /tipos-iva/{id}/impositivos` — versiones de un tipo de IVA.
- `POST /tipos-iva/{id}/impositivos` · `PUT /tipos-iva/impositivos/{impId}` ·
  `DELETE /tipos-iva/impositivos/{impId}` — alta/edición/baja (permiso `empresa.ajustes`).
- `GET /tipos-iva/{id}/impositivos/vigente?fecha=&centroId=&libro=` — resuelve el vigente.

Persistencia: esquema `catalogo`, tabla `tipo_impositivo` (RLS por empresa), migración
`TiposImpositivos`. **Tests**: unitarios de validación y resolución (vigencia por fecha y preferencia
de centro); integración de alta/edición/baja y del vigente según la fecha de operación.

## Ficha logística y de comercio exterior del artículo

Además de precio, IVA, unidades y stock, el artículo guarda su **ficha logística** (todo opcional):

- **Dimensiones** (alto/ancho/fondo, cm) y **peso** neto y bruto (kg).
- **Código de barras / EAN** y **marca** y **fabricante**.
- **País de origen** (ISO-3166 alfa-2) y **código Intrastat/TARIC** de la nomenclatura combinada, para
  comercio exterior y etiquetado.

Son campos del propio `Producto` (aditivos, se normalizan: país a ISO-2, textos recortados, valores no
positivos → nulos). Migración `ArticuloLogistica`. API: viajan en `DatosProducto`/`ProductoDto`
(mismo `POST`/`PUT /productos`). UI: pestaña **«Unidades y logística»** de la
ficha del artículo. Tests: unitarios de normalización e integración de alta y relectura.

## Catálogo de características (ejes de variante)

Las **variantes** de artículo (plantilla/variante con atributos como Talla=M, Color=Rojo) ya existían.
El **catálogo de características** las eleva: define cada eje una sola vez con sus **valores
permitidos** —«Color» = Rojo/Verde/Azul, «Talla» = S/M/L— para elegir de la lista en vez de escribir
texto libre, evitando erratas y permitiendo agrupar y filtrar de forma consistente.

`Caracteristica` (maestro del grupo): nombre + lista de valores (se normalizan: recorte y sin
duplicados ignorando mayúsculas) + activa. API `GET/POST/PUT/DELETE /caracteristicas`. Persistencia:
esquema `catalogo`, tabla `caracteristica` (columna `valores` como `text[]`), migración
`CatalogoCaracteristicas`. UI: panel **«Características»** en Datos maestros → Catálogo. Tests:
unitarios de normalización e integración del CRUD y aislamiento por grupo.

## Contabilización e IVA por familia

La familia gana valores por defecto **heredables** por sus artículos (todos opcionales):

- **Cuenta de ventas/ingresos** (700…) y **cuenta de compras/gastos** (600…): las usa la
  contabilización automática cuando el artículo no tiene cuenta propia (complementa las reglas de
  contabilización existentes).
- **IVA por defecto** (código, p. ej. `IVA21`) y **margen objetivo** (%) informativo.

Campos aditivos de `Familia` (se normalizan: cuentas e IVA en mayúsculas, margen 0-100). Migración
`FamiliaContabilizacion`. API: `PeticionFamilia`/`DatosFamilia`/`FamiliaDto` (mismo `POST`/`PUT`
`/familias`). UI: sección desplegable **«Contabilización e IVA por defecto»** en la ficha de familia.
Tests: unitarios de normalización e integración de alta/edición y relectura.
