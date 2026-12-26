# Módulo Catálogo

Gestión de **productos y servicios** y catálogo de **impuestos (IVA)**.

## Impuestos

Los tipos de IVA son un **maestro editable por empresa** (`TipoIva`, ver [tipos de IVA](../tipos-de-iva.md)), también con
los del **IGIC** en Canarias. `GET /impuestos` devuelve los activos, primero el general de la empresa, con su `clase`; es la
lista que ofrecen los desplegables de las dos interfaces. Los documentos guardan una **copia del código y del porcentaje**
aplicado, de modo que un cambio de tipos no altera los ya emitidos.

`CatalogoIva` (puerto `ICatalogoIvaEmpresa`) comprueba los códigos que se ponen en un artículo o una familia:

| Uso | Se rechaza | Código |
|---|---|---|
| Venta y compra | el tipo que la empresa no tiene | `impuesto.desconocido` |
| Venta y compra | el desactivado | `impuesto.inactivo` |
| Venta | los de importación | `impuesto.solo_compra` |
| Compra | exportación, viajeros y ventanilla única | `impuesto.solo_venta` |

El código que el artículo ya tenía se conserva sin comprobarlo: el catálogo de artículos es del grupo y el de IVA de cada
empresa, así que puede ser de otra o haberse desactivado después.

## Productos

`Producto` { **Referencia** (el código: obligatorio y único en el grupo), Nombre, **NombreEnIdiomas** (el que lleva en los documentos en otro idioma: `idiomas-documentos.md`), **Clase**, Tipo (Bien/Servicio),
DescripcionCorta (40), Descripcion (comercial), Alias, Observaciones (internas), **SeVende**, **SeCompra**,
TieneImagen, **PrecioUnitario** (venta), **PrecioCompra** (coste, para el margen; 0 si no aplica); los dos con **4 decimales**, **CodigoIva** (venta), **CodigoIvaCompra**, **SinRecargo**, Unidad, **ProveedorHabitualId** (proveedor habitual del artículo; referencia opcional a
Terceros), **FamiliaId** (familia/categoría opcional del artículo, ver más abajo; usada por las reglas
de contabilización para elegir la cuenta de ingreso/gasto), ActividadNegocioId, **OtrasActividades**, Activo }. El catálogo es del **grupo**: lo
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
- **Actividades** (A8c): la suya y hasta 30 más que también lo usan (`otrasActividades`, sin repetir). Quien tiene limitados los artículos por
  actividad lo ve si tiene **alguna** de ellas; la búsqueda (`actividadId`) también lo encuentra por cualquiera. Si solo se indican otras, la
  primera pasa a ser la suya: sin ninguna lo vería todo el mundo. En los ficheros van en una columna, separadas por punto y coma.
- **Imagen**: PNG, JPEG o WebP de hasta 1 MB, en la tabla aparte `imagen_articulo`, para que las listas no la carguen.
- **Baja y borrado**: la baja lo saca de los documentos nuevos y conserva su histórico; se puede reactivar. Eliminar solo
  borra lo que no se ha usado en ninguna empresa del grupo (`ComprobadorUso`); si no, 409 `producto.en_uso`.

### Fiscal

- **IVA de venta**: uno del catálogo de la empresa. Un artículo nuevo sin IVA toma el de su familia (o el de la más cercana de
  la que cuelga que lo tenga) y, sin él, el general de la empresa (ajuste `ventas.iva_defecto` o, si no, IVA21).
- **IVA de compra** (opcional): el que se propone al comprarlo. Vacío es el de venta, salvo que ese tipo solo se dé en las
  ventas: con criterio de caja se compra al ordinario del mismo porcentaje; con exportación o régimen de margen decide el
  proveedor. Un artículo nuevo sin IVA hereda también el de compra de la familia.
- **Sin recargo**: sus líneas no suman recargo de equivalencia aunque el cliente esté en ese régimen (el inmovilizado o lo que
  el minorista no va a revender). Vale en facturas, tickets y rectificativas.
- Cambiar el IVA de una familia no toca los artículos que ya existen. En la ficha, «Usar el IVA de la familia» lo copia.

### Ficha y lista

La ficha React (`FichaArticulo`) es la única, también en la interfaz clásica, que la abre en su marco
(`/app/ficha/articulo/{id|nuevo}[?copia={id}]`). Pestañas: Datos (con imagen), Precios ([costes, margen](#lo-que-cuesta-y-lo-que-deja-a8a), PVP con IVA, comisión, histórico), Fiscal,
Unidades y logística, Almacén (no en los servicios), Proveedores, Composición, Variantes, Datos adicionales y Notas.
**Duplicar** abre un alta con todo lo del original menos su código, su código de barras, su imagen y sus datos adicionales.
La lista busca por código, nombre, alias, descripción corta y código de barras, y filtra por uso, familia, clase y bajas.

El **Tipo** decide si una venta del artículo lleva recargo de equivalencia (solo los bienes; ver
`facturacion.md`). La importación toma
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

Es del **grupo**: todas sus empresas comparten las familias. El **código** es obligatorio y único sin distinguir mayúsculas; si
no se escribe, toma el siguiente número (`001`, `002`…). Una familia no puede colgar de sí misma ni de una de las suyas. El
árbol se recorre en memoria para calcular la **ruta completa** («A > B > C») y el **nivel** de cada familia.

El artículo se enlaza a una familia por `FamiliaId`. El texto `Producto.Familia` y las **reglas de contabilización** llevan el
nombre: al **cambiar el nombre** de la familia cambian también los dos, en todas las empresas del grupo (función
`catalogo.renombrar_familia`). Un artículo de una familia de baja se sigue pudiendo guardar; uno nuevo no la admite.

#### Lo que reciben los artículos nuevos (A4a)

Una familia fija lo que quiera de esto (`ValoresFamilia`); lo que deja vacío lo **hereda** de la familia más cercana de la que
cuelga que lo tenga (`Efectivos`):

| Valor | Efecto en un artículo nuevo |
|---|---|
| Prefijo del código | Sin código, toma el siguiente con ese prefijo: `LIB-0001`, `LIB-0002`… |
| Clase, unidad, se vende, se compra | Los de la ficha |
| Control de stock y trazabilidad | No se aplican a un servicio |
| IVA de venta y de compra | Los del catálogo de la empresa que da el alta; si no tiene ese código, su general |
| Proveedor habitual | Ha de ser un proveedor del grupo |
| Margen objetivo (0 a menos de 100 %) | La ficha del artículo propone el precio de venta que lo da y avisa si no se llega |
| Código Intrastat y país de origen | No se aplican a un servicio |
| Comisión del comercial (0 a 100 %) | No se copia: se mira al vender, así que cambiarla vale para todos sus artículos (ver [comisiones](comisiones.md)) |

Se aplican a lo que el alta **no trae**, venga de la ficha, de la API o de un fichero CSV (columna `familia`, por código, nombre
o ruta). `heredarDeFamilia: false` en `POST /productos` guarda el artículo tal cual: la ficha React lo usa porque ya ha puesto
los valores a la vista. Las **variantes** toman la familia, la logística y el IVA de su plantilla.

Cambiar la familia **no cambia los artículos que ya tiene**. Para eso hay dos procesos, en la pestaña Artículos:

- **Aplicar valores de la familia** (`POST /familias/{id}/aplicar`): se eligen los valores y se ve qué cambia antes de
  hacerlo. El IVA de compra, el proveedor, el código Intrastat y el país solo rellenan lo vacío, salvo con `sobrescribir`. Un
  artículo con existencias en alguna empresa conserva su clase, su control de stock y su trazabilidad, y sale en la lista de
  omitidos. La unidad no se cambia así: hay existencias, precios y documentos en ella.
- **Cambiar de familia** (`POST /familias/{id}/articulos`): los elegidos o todos los de una familia. Conservan sus datos.

#### Baja y eliminación

Dar de **baja** una familia da de baja también las que cuelgan de ella; al **reactivar** se elige si vuelven con ella, y hace
falta que esté activa la de arriba. **Eliminar** solo es posible si nada la usa: subfamilias, artículos, comisiones de
comerciales y reglas de contabilización (`familia.en_uso`, con el motivo).

| Endpoint | Uso |
|---|---|
| `GET /familias` · `/familias/{id}` · `/familias/arbol` | Lista con ruta, nivel, valores propios, `efectivos` y nº de artículos; una; árbol anidado |
| `POST /familias` · `PUT /familias/{id}` | Alta y cambio (solo se cambia lo que se manda) |
| `POST /familias/{id}/baja` · `/reactivar?subfamilias=true` · `DELETE /familias/{id}` | Baja, vuelta y eliminación |
| `POST /familias/{id}/aplicar` · `/familias/{id}/articulos` | Los dos procesos sobre sus artículos |
| `GET /productos/siguiente-codigo?familiaId=` | El código que tomará un artículo nuevo de la familia |
| `GET /productos/buscar?familiaId=&soloEsaFamilia=&sinFamilia=` | Incluye las subfamilias salvo `soloEsaFamilia`; `sinFamilia`, los que no tienen |

La ficha React (`FichaFamilia`) es la única, también en la interfaz clásica (`/app/ficha/familia/{id|nuevo}[?padre={id}]`).
Pestañas: Datos (con sus subfamilias), Artículos nuevos, Fiscal, Contabilidad, Artículos (margen de cada uno frente al objetivo)
y Datos adicionales. Cada campo vacío dice qué hereda y de quién. Código, IVA, proveedor, margen y prefijo se pueden marcar como
obligatorios en Personalización. Migraciones `FamiliaCompleta` (Catálogo) y `FuncionesFamilia` (Organización): la primera
numera las familias sin código, separa los códigos repetidos, enlaza los artículos que solo tenían el nombre de una familia y
quita los márgenes de 100 % o más. Tests: `FamiliaValoresDefectoTests` y `FamiliasCompletasTests`.

### Unidades de medida

El maestro `unidad_medida` es del **grupo**. La primera vez que se consulta se crean las **43 estándar** (unidades, envases,
peso, volumen, longitud, superficie, tiempo y energía) y, además, las que ya usaran los artículos. Cada una tiene código,
nombre y plural, **otras formas de escribirla** (`cj`, `cjs`, `cajas` → `caja`; `palet`, `pallet` → `palé`), qué mide, los
decimales con los que se cuenta y el **código EDI** de la Recomendación 20/21 de la UNECE (`KGM`, `XBX`…), que es el que piden
los pedidos y albaranes electrónicos.

- Los artículos guardan siempre el **código del maestro**: al escribir «Cajas» en una ficha, un fichero o un pedido se guarda
  `caja`. Una unidad que no exista se crea como **propia**, en lugar de rechazar el artículo.
- **Cambiar el código** lo cambia en todos los artículos. Las estándar no se eliminan: se dan de **baja** y se pueden
  **restablecer** a los datos de la lista. Las propias se eliminan si ningún artículo las usa o se **unifican** con otra.
- Una sola es la de los **artículos nuevos** (`porDefecto`; de origen, `ud`), y no se puede dar de baja.

### Unidades y envases del artículo

El artículo tiene una **unidad base** (`Unidad`), en la que se guardan las existencias y se expresan los precios, y hasta 20
**unidades más** (`unidades`), cada una con lo que contiene: *caja* = 6 ud, *palé* = 80 **cajas** (`enUnidad`). El sistema
calcula las unidades base de cada una siguiendo la cadena (`factor`: 480) y rechaza las que se contienen a sí mismas. La
**tara** es el peso del envase vacío; con ella y el peso del artículo sale el peso bruto de cada envase (el del palé incluye el
de sus cajas).

`UnidadCompra` y `UnidadVenta` son dos de esas unidades (o la base). `FactorCompra`/`FactorVenta` salen de la tabla; se
admiten aún en la API para quien solo indique unidad y factor.

**Todo el sistema opera en unidad base** (inventario, facturación, producción) y convierte en los bordes:

- **Pedido de compra**: cada línea lleva su unidad y **congela las unidades base que contenía** al pedirla. Al recibir entran
  esas, aunque después cambie el envase en la ficha.
- **Reposición y encargos**: lo que falta se calcula en unidades base y se propone en la unidad de compra, redondeado hacia
  arriba a envases completos, con el precio de esa unidad (20 botellas que faltan → 4 cajas de 6).

### Códigos de barras

Un artículo tiene **los códigos que haga falta** (`codigosBarras`), cada uno en su unidad: el EAN-13 en la botella y el DUN-14
en la caja. El código no se repite en el grupo y se guarda una **clave** de 14 cifras, de modo que un UPC-A y su EAN-13
equivalente son el mismo. Se comprueba el **dígito de control** de EAN-13, EAN-8, UPC-A y DUN-14; los que no lo cumplan solo se
admiten como código **interno**. Uno de ellos es el **principal** (`codigoBarras`, el que se imprime).

`GET /productos/por-codigo?codigo=` es la única puerta de lectura. Entiende el código de barras de cualquier unidad, las
**etiquetas GS1** (GS1-128, DataMatrix, QR; de ellas salen lote, caducidad, serie, cantidad y peso) y el código del artículo, y
devuelve el artículo, la unidad leída, su `factor` y la `cantidad` en unidades base. Con `uso=Venta|Compra` avisa si el artículo
no se vende o no se compra. Lo usan el punto de venta, las líneas de los documentos, los movimientos, los recuentos y los
pedidos de compra: leer una caja de 6 en el mostrador añade 6 botellas.

Las importaciones de artículos, precios, facturas de proveedor y existencias reconocen también cualquiera de los códigos.

#### Etiquetas (A8c)

De uno o de muchos artículos se imprimen etiquetas con su nombre, su código, su código de barras y su precio, en hojas A4 de adhesivos o en
rollo para una impresora de etiquetas. Salen de la lista de artículos (los elegidos), de la ficha, de cada lote en **Existencias**, del informe
de códigos de barras y, marcando la casilla, de la **recepción de un pedido de compra**, tantas como ha entrado y con su lote. Le basta con
ver artículos a quien las imprime.

- Se etiqueta **la unidad o la caja**, cada una con su código y su precio. Si una caja no tiene código, sale sin él: el del artículo se leería
  como una unidad. Si es el artículo el que no lo tiene, lleva su **código de artículo** en barras (Code 128), salvo que se quite.
- Los códigos se dibujan con la norma de cada uno (EAN-13, EAN-8, UPC-A, ITF-14 y Code 128), con sus márgenes en blanco y con barras de al menos
  0,25 mm. Si en la etiqueta no caben así, no se ponen y se avisa.
- Con **lote o caducidad**, el código es un GS1-128 con el artículo, la caducidad y el lote, que el lector del ERP ya entiende. Necesita
  etiquetas de unos 80 mm; en las menores el lote y la caducidad van solo escritos.
- El **precio** es el de venta normal o el de una tarifa, con IVA o sin él, y si se quiere, a cuánto sale el kilo.
- Se ve la primera etiqueta antes de imprimir, y lo que no va a salir como se espera. Una hoja empezada se aprovecha indicando la primera
  etiqueta libre. El ordenador recuerda la hoja y lo que se imprimió la última vez.
- De un artículo con variantes se etiquetan sus variantes. Hasta 5.000 etiquetas de una vez.

`CodigoDeBarrasPdf` calcula las barras y `GenerarPdfEtiquetas` coloca las etiquetas (`documentos.md`).

### Trazabilidad: lote o número de serie

El artículo declara su **modo de seguimiento** (`Seguimiento`): `Ninguno` (por defecto), `Lote`
(varias unidades comparten un código de lote; útil para caducidades o control sanitario) o `Serie`
(cada unidad es única). `RequiereLoteOSerie` indica si sus movimientos de stock deben llevar lote.
El seguimiento vive en el artículo; la trazabilidad efectiva (existencias y movimientos por lote) la
lleva el módulo **Inventario**, que no deja entrar uno de estos artículos sin su lote o su número de serie.

La ficha del artículo y la de la familia dicen además su **vida útil**, los **días mínimos** que le tienen que quedar a un lote para
servirlo y **qué lote sale primero** (el que antes caduca o el que antes entró): ver [Lotes y caducidades](lotes-caducidad.md).

### Kits y artículos que se fabrican (A7d)

Un artículo puede llevar otros (`Componentes`), en su orden y con la cantidad por unidad del compuesto, en la unidad base de cada uno.
Hay dos clases (`TipoComposicion`):

| | **Kit** | **Se fabrica o se confecciona** |
| --- | --- | --- |
| Existencias | No tiene: al venderlo salen las de sus componentes | Las suyas: entran al fabricarlo o montarlo y entonces se gastan los componentes |
| Merma | No | Un % de más en cada componente, que cuenta en el coste, en el montaje y en la orden de fabricación |
| Precio de compra | Siempre lo que cuestan sus componentes | Lo mismo, si se marca; si no, el de la ficha |
| Precio de venta | El de la ficha o la suma de los de sus componentes, con un ajuste en cada uno y otro del conjunto | Igual |

Reglas: al menos un componente, cantidades mayores que 0, sin repetir, sin llevarse a sí mismo a ningún nivel (`composicion.circular`) y hasta
10 niveles. Un artículo con existencias no puede pasar a kit (`composicion.kit_con_existencias`): antes hay que darles salida.

- **Precios al día.** Al guardar un artículo se recalculan los compuestos que lo llevan, a cualquier nivel, y los que cambian quedan en su
  histórico de precios. Las tarifas y las condiciones de cliente se aplican después, como en cualquier artículo.
- **En los documentos de venta** la línea guarda lo que llevaba el kit al ponerlo (`linea.kit`, `KitDeLinea`): si mañana cambia, el pedido se
  sirve y la factura se rectifica con lo que se vendió. El albarán, el ticket y la factura directa sacan los componentes con sus lotes, y la
  anulación y la rectificativa los devuelven. Reposición y las existencias comprometidas cuentan los componentes. Con «Imprimir lo que
  lleva», presupuesto, pedido, albarán, factura y ticket lo detallan debajo («6 ud · Aceite 1 l»).
- **Carta de porte.** El kit va como un bulto si su ficha tiene peso y nada de lo que lleva es mercancía peligrosa; si no, va por componentes.
- **La ficha** (pestaña Composición) enseña lo que cuesta, a cuánto se vende, el margen, cuántos se pueden servir o hacer con lo que hay, en qué
  otros compuestos se usa el artículo y si ya existe otro con la misma lista, y propone el peso de sus componentes.

Los compuestos que ya había quedan como «Se fabrica», que es como funcionaban. Migraciones `KitsYEscandallos`, `KitDeLinea` (Facturación) y
`CantidadUnitariaPlan` (Producción). Pruebas: `ComposicionTests` y `CompuestosTests`.

### Referencias del cliente (A7e)

Muchos clientes, sobre todo las cadenas, piden y casan las facturas con **su** código. `ReferenciaCliente` guarda cómo llama un cliente, o
todos los de un tipo de cliente, a cada artículo: su código (obligatorio, hasta 60 caracteres), su nombre, su código de barras, desde y hasta
cuándo vale y unas notas. Son del grupo: valen en todas las empresas.

- **Cuál vale.** De las vigentes ese día, la que empezó más tarde. Primero la del cliente y, si no tiene, la de su tipo. Para cambiar de
  código se añade otra con su fecha: la de antes no hay que tocarla. No puede haber dos que empiecen el mismo día (`referencia_cliente.repetida`).
- **En los documentos de venta.** Presupuesto, pedido, albarán, factura y ticket guardan en cada línea la referencia con la que se hicieron
  (`linea.referenciaCliente`) y la imprimen como «Su ref.: …»; la Facturae la lleva en `AdditionalLineItemInformation`. Si no se escribe otra
  descripción, la línea sale con el nombre que le da el cliente. El pedido hereda la del presupuesto, el albarán y la factura la del pedido, y
  la rectificativa la de la factura: cambiarla después no toca lo ya hecho.
- **Para vender.** Con el cliente elegido, el buscador de artículos y el lector de códigos (también en el punto de venta) entienden su código,
  su nombre y su código de barras. Si un código es nuestro para un artículo y del cliente para otro, o el cliente lo usa para varios, no se
  elige ninguno: se avisa (`producto.codigo_de_varios`).
- **Dónde se ponen.** Pestaña «Referencias» del cliente y del tipo de cliente, y pestaña «Clientes» del artículo. Se copian de otro cliente o
  tipo sin pisar las que ya haya, y se leen de un Excel o CSV: basta el código del cliente y, para saber el artículo, el nuestro o su código de
  barras. Sin fecha se corrigen las de ahora; con fecha se añaden desde ese día. Antes de aplicar se enseña qué cambia.
- **También** en la lista de precios de un cliente (pantalla, PDF y CSV) y en el catálogo del portal.

Borrar el cliente se lleva las suyas; un tipo de cliente con referencias no se puede borrar. Migraciones `ReferenciasCliente` (Catálogo),
`ReferenciaClienteDeLinea` (Facturación) y `UsoReferenciasCliente` (Organización). Pruebas: `ReferenciaClienteTests` y `ReferenciasClienteTests`.

### Impuesto de los envases de plástico (A7f)

La Ley 7/2022 (arts. 67 a 83) grava con 0,45 € cada kilo de plástico **no reciclado** de los envases no reutilizables. La ficha dice qué
plástico lleva una unidad base (`Producto.Plastico`, pestaña Logística; se hereda en las variantes y va en el CSV de artículos):

| Campo | Qué es |
|---|---|
| `clave` | `Envase` (a), `Semielaborado` (b) o `Cierre` (c), las del modelo 592 |
| `kg` · `kgReciclado` | Kilos por unidad y, de ellos, los reciclados. Lo reciclado solo descuenta con su certificado UNE-EN 15343 (`certificado`): sin él se guarda, pero tributa |
| `regimen` | `Sujeto`, o el motivo por el que no tributa: art. 73.c y d, 75.a, c y g. Un `Envase` no puede ir por el 75.g |
| `fabricado` | El envase lo fabrica la empresa: es quien repercute el impuesto al venderlo. Si no, ya lo pagó al comprarlo |

Lo que cambia con quien compra está en la pestaña Fiscal del **cliente**: la exención de lo que se le vende (uso sanitario, o semielaborados y
cierres que no usa para envases) con la fecha de su declaración previa, y si pide que la factura diga el impuesto ya pagado por los envases que
la empresa no fabrica. Lo que se vende fuera de España no tributa: lo decide su país. Cómo sale en los documentos: [Facturación](facturacion.md#impuesto-de-los-envases-de-plástico).
Migraciones `PlasticoArticulo` (Catálogo) e `ImpuestoPlasticoCliente` (Terceros). Pruebas: `PlasticoArticuloTests` y `ClientePlasticoTests`.

### Variantes de artículo

Un artículo puede tener **variantes** (talla, color, sabor…). Cada variante es **un artículo real**
(su propio SKU): hereda del padre el tipo, la familia, el IVA, la unidad, los factores, la logística y el seguimiento, y tiene su
propio **código** (`CAM-0001`…), **precio** y **stock**. El padre queda marcado como **plantilla** (`EsPlantilla`) y la variante
guarda `ProductoPadreId` y sus **atributos**: una [característica](#características-a4b) de tipo lista y uno de sus valores, en
su orden (`ResumenVariante`: «M · Rojo»). No hay variantes de una variante, ni dos iguales de la misma plantilla
(`variante.repetida`).

- `POST /productos/{id}/variantes` crea una, con su código si se quiere. Cada atributo va por el id de la característica o por su
  nombre; si no hay ninguna que se llame así, se da de alta (de lista y abierta a valores nuevos).
- `POST /productos/{id}/variantes/combinar` crea todas las que faltan de las combinaciones de varios valores (tallas × colores),
  hasta 200 de una vez, y dice cuáles ya existían.
- `GET /productos/{id}/variantes` las lista.

Como cada variante es un artículo normal, funcionan sobre ella —sin nada extra— el stock, los lotes/series, la composición y
las unidades. La pestaña «Variantes» de la ficha las enseña con una columna por característica y crea las que faltan marcando
valores.

## Histórico de precios

Cada alta de producto y cada **cambio de precio** (de venta o de compra) añade una fila a
`historico_precio` { ProductoId, PrecioVenta, PrecioCompra, RegistradoEn, Usuario, Proceso, Detalle } (RLS por grupo,
solo-inserción). `Proceso` dice cómo se cambió: a mano, modificación en bloque, fichero, al recibir la compra (con su documento en
`Detalle`) o por sus componentes. Permite ver la **evolución de precios** de un artículo en el tiempo.
`GET /productos/{id}/precios` la expone (más reciente primero). Los cambios del de venta salen también en
[Cambios de precio](tarifas.md#los-cambios-de-precio), junto a los de las tarifas y los clientes.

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
  cambian el total), más recientes primero, con el stock resultante tras cada uno, su almacén, ubicación, lote, coste y documento.
  Con `?traspasos=true` van también los traspasos. En la ficha se ven y se dan de alta en la pestaña **Existencias**, con lo que hay por
  almacén, ubicación y lote (ver `inventario.md`).
- **Venta**: al emitir una **factura** o un **ticket**, Facturación llama al puerto `IStockVentas`
  (también lo implementa Inventario), que saca por FEFO del almacén del documento —o del almacén por
  defecto— la parte de cada línea **no entregada ya con albarán**. La venta nunca se bloquea por falta
  de stock: si no llega, la existencia queda en negativo y el descuadre se ve en el inventario.
- Las tablas `catalogo.existencia_simple` y `catalogo.movimiento_stock` quedan como **archivo** del
  libro anterior: ya no se escriben. La migración `UnificarLibroExistencias` (Inventario) trasladó su
  contenido (ver [Inventario](inventario.md#un-solo-libro-de-existencias)).

## Niveles de reposición

Cada artículo con control de stock guarda cuatro niveles de reposición (`PUT /productos/{id}/niveles-stock`):
`StockMinimo`, `StockMaximo`, `PlazoEntregaDias` (lead time del proveedor) y `StockSeguridad` (colchón).

Valen para toda la empresa; en Inventario se afinan [por almacén y temporada](inventario.md#niveles-de-stock-por-almacén-y-temporada). Con ellos y
con lo que falta para servir se calcula la [reposición](compras.md), que está en Compras.

Así se pide **cuándo** y **cuánto** según la demanda, no por un mínimo fijo que se queda corto o sobra.

### Multiproveedor

Un artículo puede comprarse a **varios proveedores**. De cada uno se guardan sus **condiciones** (`ProveedorArticulo`,
una por artículo y proveedor) y sus **precios** (`PrecioProveedor`):

- **Cómo se le pide**: su referencia y su descripción del artículo, unidad de pedido (una de las del artículo; por defecto la
  de compra), mínimo y múltiplo en esa unidad (pedir 5 con múltiplo 4 son 8), plazo en días, observaciones y si se le sigue
  pidiendo (`activo`: si no, se conserva pero no se recomienda).
- **A qué precio**: en qué unidad y por cuántas se da (`precioPor`: 315 € cada 100 paquetes), en qué divisa y la lista de
  precios. Cada precio vale **desde** un día (y, si es una oferta, **hasta** otro) y **a partir de** una cantidad de la unidad
  de pedido, con dos descuentos en cascada, PVP recomendado y su origen (ficha, albarán, oferta adjudicada, modificación de precios o tarifa
  del proveedor) con el documento.

De las listas que valen un día manda **la que ha empezado más tarde**; al acabar una oferta vuelve la tarifa anterior. Dentro
de la lista se aplica el mayor tramo que alcanza la cantidad y, si no llega a ninguno, el primero. Un precio nuevo empieza una
lista desde su día y la anterior queda en el histórico (`FijarPrecio`). El precio neto por unidad base es
`precio × (1 − dto1) × (1 − dto2) / precioPor / factor`; en otra divisa se pasa a euros con el tipo de cambio de la empresa.

El **proveedor habitual** es uno, el de la ficha del artículo. Si una unidad cambia de nombre o el artículo deja de usarla,
las condiciones la siguen o pasan a la unidad base sin que cambie lo que cuesta. Una variante nueva y la copia de un artículo
llevan sus proveedores sin la referencia, que identifica a cada artículo. Un proveedor de baja se conserva donde estaba, pero
no se añade a otros artículos.

Al recibir un pedido de compra quedan anotados en las condiciones la **última compra** (fecha, cantidad, precio y albarán) y, si se
pactó otro precio, el nuevo desde el día del pedido: ver
[compras](compras.md#precio-de-la-línea-y-precios-nuevos-al-recibir-a5b).

La [reposición](compras.md) propone un proveedor por artículo con estas condiciones (nunca uno de baja o bloqueado para pedidos). Entre los que
las tienen, el más barato o el más rápido se deciden con lo que hay que pedirle a cada uno (su unidad, mínimo y múltiplos) y el precio de esa
cantidad en euros; a igualdad gana el habitual, y el que no tiene precio o plazo no puede ser el mejor. Sin proveedores con condiciones se propone el
habitual al precio de compra de la ficha.

### Lo que cuesta y lo que deja (A8a)

La pestaña Precios de la ficha enseña lo que cuesta el artículo se mire como se mire (`GET /productos/{id}/costes`), por unidad base:
el precio de compra de la ficha o la suma de sus componentes, el coste medio, el de la entrada más antigua que queda (FIFO) y el de la
última, con su fecha y su documento, en el almacén de la empresa, y el precio de hoy de cada proveedor pidiéndole lo mínimo (con
`compra.leer`). Marca el que valora las existencias. De cada uno, lo que deja con el precio de venta, el margen y a cuánto habría que
venderlo para llegar al margen de su familia; un botón pone ese precio. También se puede escribir el **margen**: calcula el precio de
venta que lo deja, a céntimos hacia arriba (con cuatro decimales por debajo de 1 €). El margen es siempre **sobre el precio de venta sin IVA**.

El informe de [márgenes](informes.md#márgenes-a8a) hace lo mismo con todos los artículos.

### Cambiar los precios de muchas fichas a la vez (A8a)

`PreciosDeFicha` (`POST /productos/precios`) cambia el precio de venta o el de compra de la ficha de los artículos elegidos o de todos los
que se venden (o se compran) de una familia y una marca. Se usa desde Márgenes y desde la pestaña Artículos de una familia:

- **De dónde se parte**: del precio que tienen o de un coste (el de la ficha, el medio del almacén o el de la última entrada). El precio
  de compra puede partir del que tiene o de lo que ha costado de verdad.
- **Origen**: un porcentaje, un importe, un margen sobre la venta o el margen objetivo de la familia de cada uno.
- **Redondeo**: a múltiplos o terminado en ,90, ,95 o ,99, también sobre el precio con el IVA de cada artículo (`conIva`), que es el que
  ve el público.
- **No reducir ningún precio** (`soloSubir`): los que saldrían más baratos se quedan como están.

Con `previsualizar` (lo normal) solo dice cómo quedan, el margen que dejan y los avisos: queda por debajo del coste, cambia mucho o no ha
entrado en el almacén y se parte del coste de la ficha. El que no se puede calcular se queda como está y dice por qué: su precio sale de sus
componentes, no tiene coste o su familia no dice qué margen se quiere. Una plantilla lleva el precio a sus variantes, y los compuestos que
la llevan se recalculan. Los de una tarifa se [calculan en ella](tarifas.md).

### Muchas fichas a la vez: importar, exportar, cambiar y copiar (A8b)

`CamposArticulo` tiene la lista de los datos de la ficha que se pueden escribir desde fuera: unos setenta (datos, precios e impuestos, unidades
y códigos, compras y stock, logística, mercancía peligrosa, plástico, contabilidad de la empresa activa) más las características del grupo. De
cada uno sabe cómo se titula en un fichero, cómo se lee, cómo se escribe y si se puede poner igual en muchos. `EditorDeFichas` es el único que
los aplica, con las mismas validaciones que la ficha, y todo lo demás pasa por él:

- **Solo se toca lo que cambia.** Lo que el fichero no trae y las celdas vacías se quedan como están; con `vaciosBorran`, una celda vacía
  quita el dato (también si se ha vaciado la columna entera).
- **Una fila con error no estropea a las demás**: se queda entera como estaba, dice por qué y las buenas se guardan. Un número o un valor que
  no se entiende es un error; antes se ignoraba.
- **Se ve antes** (`previsualizar`): qué artículos son nuevos y qué dato pasa de qué a qué en los demás.
- El histórico de precios guarda que fue una importación, con el nombre del fichero, un cambio en bloque o una copia.

**Importar** (Maestros → Importar artículos, o «Importar» en la lista): un Excel (.xlsx) o un CSV, con hasta 50.000 filas y las columnas en
cualquier orden. `LectorArticulos` las reconoce por su título (admite varios nombres de cada dato) y deja indicar a mano las demás. El artículo
se busca por su código o, si no trae, por su código de barras. Se elige si se dan de alta los nuevos, si se cambian los que ya existen o las dos
cosas. Familias, proveedores, actividades y centros tienen que existir; las marcas y los fabricantes que falten se crean. La plantilla
descargable trae todas las columnas y una hoja que explica qué se escribe en cada una.

**Exportar fichas** saca un Excel con esas mismas columnas, todas o por grupos de datos, de los artículos elegidos, los que se ven o toda la
búsqueda. Vuelve a entrar tal cual: sin tocar nada, la importación dice que no cambia ninguno.

**Cambiar datos** pone el mismo valor (o lo quita) en los artículos elegidos o en todos los de la búsqueda. No se puede con lo que es de cada
uno: código, nombre, códigos de barras y unidades con su factor.

**Copiar** da de alta una copia de cada uno con el siguiente código de su familia, cambiando si se quiere un texto del nombre («2026» por
«2027») y otros datos. Sin cambio en el nombre se le añade «(copia)». No se copian códigos de barras, componentes, proveedores ni variantes.

**Eliminar** borra hasta 500 artículos elegidos que no se hayan usado y dice por qué no se pueden borrar los demás, que se pueden dar de baja.

Quedan fuera los datos adicionales de la ficha y crear variantes desde el fichero (se generan en la ficha de su plantilla).

### Cambiar muchos precios de compra a la vez (A5c)

`TarifasDeCompra` pone precios nuevos en varios artículos. Las dos formas de hacerlo enseñan antes qué cambia
(`previsualizar`, lo normal) y siguen las mismas reglas:

- El precio nuevo empieza el día que se diga y el anterior queda en el histórico. Con fecha de fin es una **oferta**: al acabar
  vuelve la tarifa.
- **Una tarifa nueva no pisa la oferta en curso**: empieza el día siguiente a que acabe, y se calcula sobre la tarifa, no sobre la
  oferta. Una oferta no puede empezar el mismo día que la tarifa sin fin que ya hay: ocuparía su sitio.
- Se avisa si el artículo está de oferta o ya tiene puesto un precio posterior.
- Si se pide (`costeFicha`), el precio de compra de la ficha pasa a ser el nuevo cuando el proveedor es el habitual y el precio
  ya vale hoy.

**Modificar en bloque** (`POST /precios-compra/modificar`): un porcentaje, un importe o los dos descuentos, en todos los tramos de
las condiciones elegidas, redondeando si se quiere a múltiplos de 0,01 a 1 €.

**Importar la tarifa del proveedor** (`POST /precios-compra/importar`): un Excel (.xlsx) o un CSV con las columnas que use el
proveedor. `LectorTarifa` busca la fila de títulos aunque lleve antes un membrete, reconoce las columnas por su nombre y, si falta
la del precio o la del código, pide que se indique (`mapa`). Entiende CSV en UTF-8 o en la codificación de Windows, comas
decimales, símbolos de moneda y descuentos «40+5», y se salta los rótulos. Cada fila se busca por la referencia del proveedor, el
código de barras y nuestro código, en ese orden; varias filas del mismo artículo son sus tramos por cantidad. Lo que el fichero
no trae (descuentos, mínimo, plazo…) se conserva. De cada fila se dice si el precio sube, baja, sigue igual o es nuevo, si no se
encuentra el artículo o qué está mal escrito, y se avisa si cambia más de un 50 % (suele venir en otra unidad). También se listan
los artículos que se le compran y no vienen en su tarifa. Admite hasta 50.000 filas.

## API

| Método | Ruta | Auth | Descripción |
|---|---|---|---|
| `GET` | `/impuestos` | JWT | Tipos de IVA e IGIC activos de la empresa, el general primero. |
| `GET` | `/productos` | JWT + empresa | Lista de productos activos. |
| `GET` | `/productos/buscar` | JWT + empresa | Búsqueda paginada: `texto` (nombre, código, alias, descripción corta, marca o código de barras), `familiaId`, `marcaId`, `fabricanteId`, `clase`, `uso` (`Venta`\|`Compra`), `clienteId` (busca también por cómo los llama él y lo devuelve en `delCliente`), `incluirInactivos`, `pagina`, `tamanoPagina`. |
| `GET` | `/productos/{id}` | JWT + empresa | Obtiene un producto. |
| `GET` | `/productos/{id}/precios` | JWT + empresa | Histórico de precios del producto, con quién y cómo los cambió. |
| `GET` | `/productos/{id}/costes` | JWT + empresa | Lo que cuesta: ficha o componentes, medio, FIFO, última entrada y cada proveedor (A8a). |
| `POST` | `/productos/precios` | permiso `producto.gestionar` | Cambia en bloque el precio de venta o de compra de las fichas (A8a): `precio`, `partida`, `modo`, `valor`, `productoIds` o `familiaId` y `marcaId`, `multiplo`, `menos`, `haciaArriba`, `conIva`, `soloSubir` y `previsualizar`. |
| `GET` | `/productos/etiquetas/formatos` | permiso `producto.leer` | Hojas y rollos de etiquetas de artículos (A8c). También vale `rollo-ANCHOxALTO` en milímetros. |
| `POST` | `/productos/etiquetas/articulos` | permiso `producto.leer` | Los artículos de una `seleccion` (`ids`) con sus unidades, sus códigos y sus existencias; los que tienen variantes, por sus variantes. |
| `POST` | `/productos/etiquetas/muestra` · `/etiquetas/pdf` | permiso `producto.leer` | La primera etiqueta en PNG con cuántas son y los `avisos`, y el PDF. `lineas` (`productoId`, `unidad`, `copias`, `lote`, `caducidad`) y `opciones` (`formato`, `posicion`, `nombre`, `codigo`, `codigoBarras`, `codigoSiFalta`, `marca`, `precio`: `Ninguno`, `ConIva`, `SinIva`; `tarifaId`, `precioPorKilo`). |
| `GET` | `/productos/campos` | JWT + empresa | Los datos de la ficha que se importan, exportan o cambian en bloque (A8b): `clave`, `nombre`, `grupo`, `clase`, `ayuda`, `opciones`, `enBloque`, `exportable`. |
| `POST` | `/productos/importar` | permiso `producto.gestionar` | Da de alta y cambia artículos con un Excel o un CSV (A8b): `contenidoBase64` o `contenido`, `nombre`, `mapa` (clave → columna), `siYaExiste` (`Rechazar`, lo normal; `Actualizar`, `Omitir`), `soloExistentes`, `vaciosBorran` y `previsualizar`. |
| `GET` | `/productos/importar/plantilla` | JWT + empresa | Excel vacío con todas las columnas y qué se escribe en cada una. |
| `POST` | `/productos/exportar` | `datos.exportar` y `producto.leer` | Excel con las fichas: `seleccion` (`ids` o los filtros de la búsqueda) y `grupos`. |
| `POST` | `/productos/modificar` | permiso `producto.gestionar` | Pone los mismos `valores` (clave → texto; nulo lo quita) en los de la `seleccion`. |
| `POST` | `/productos/copiar` | permiso `producto.gestionar` | Copia los de la `seleccion`: `buscar` y `por` en el nombre, y `valores`. |
| `POST` | `/productos/eliminar` | permiso `producto.gestionar` | Elimina los `ids` sin usar (500 como mucho) y devuelve en `enUso` los demás, con el motivo. |
| `POST` | `/productos` | permiso `producto.gestionar` | Crea un producto. **201** |
| `PUT` | `/productos/{id}` | permiso `producto.gestionar` | Actualiza un producto. |
| `GET` | `/productos/por-codigo` | JWT + empresa | Artículo de un código leído (`codigo`, `uso=Venta\|Compra`, `clienteId`): de barras de cualquier unidad, etiqueta GS1 o código del artículo, con la unidad y las unidades base. |
| `GET` | `/productos/siguiente-codigo` | JWT + empresa | Código que tomaría un alta sin código (`prefijo` opcional). |
| `POST` | `/productos/{id}/baja` · `/reactivar` | permiso `producto.gestionar` | Da de baja o reactiva. |
| `DELETE` | `/productos/{id}` | permiso `producto.gestionar` | Elimina si no se ha usado; si no, **409** `producto.en_uso`. |
| `GET` · `PUT` · `DELETE` | `/productos/{id}/imagen` | JWT + empresa · permiso `producto.gestionar` | Imagen del artículo (`PUT` con `base64`). |
| `GET` · `PUT` | `/productos/{id}/composicion` | JWT + empresa · permiso `producto.gestionar` | Componentes, tipo de compuesto y sus reglas de precio, con el escandallo. |
| `GET` | `/productos/{id}/usos` | JWT + empresa | En qué compuestos entra, a cualquier nivel. |
| `POST` | `/productos/composiciones/iguales` | JWT + empresa | Compuestos con esos mismos componentes y cantidades. |
| `GET` · `POST` | `/productos/{id}/variantes` | JWT + empresa · permiso `producto.gestionar` | Variantes del artículo. |
| `GET` | `/productos/{id}/stock` | JWT + empresa | Histórico de movimientos de stock. |
| `POST` | `/productos/{id}/stock` | permiso `producto.gestionar` | Registra un movimiento de stock. |
| `PUT` | `/productos/{id}/niveles-stock` | permiso `producto.gestionar` | Fija niveles de reposición: mínimo, máximo, plazo de entrega y stock de seguridad. **204** |
| `GET` · `PUT` | `/productos/{id}/proveedores` | JWT + empresa · permiso `producto.gestionar` | Proveedores del artículo con sus condiciones y precios. `PUT` deja los que se envían y ninguno más; de los que ya estaban solo cambia lo que se manda (sin `precios`, los conserva; `precioCompra` pone el precio de la unidad base desde hoy). |
| `GET` · `POST` | `/referencias-cliente` | JWT + empresa · permiso `producto.gestionar` | Las de un cliente (`clienteId`) o de un tipo de cliente (`tipoClienteId`); añade la de un artículo. |
| `PUT` · `DELETE` | `/referencias-cliente/{id}` | permiso `producto.gestionar` | Cambia o quita una. |
| `POST` | `/referencias-cliente/copia` · `/referencias-cliente/importar` | permiso `producto.gestionar` | Copia las de otro (`deClienteId` o `deTipoClienteId`); lee un Excel o CSV en Base64 (`previsualizar` solo dice qué cambia). |
| `GET` | `/productos/{id}/referencias-cliente` | JWT + empresa | Cómo llaman al artículo los clientes y los tipos de cliente. |
| `GET` · `POST` | `/unidades-medida` | JWT + empresa · permiso `producto.gestionar` | Lista (`soloActivas`) con cuántos artículos usan cada una; crea una propia. |
| `GET` · `PUT` · `DELETE` | `/unidades-medida/{id}` | JWT + empresa · permiso `producto.gestionar` | Ficha; cambiar el código lo cambia en los artículos; solo se eliminan las propias sin uso. |
| `GET` | `/unidades-medida/{id}/uso` | JWT + empresa | Artículos que la usan. |
| `POST` | `/unidades-medida/{id}/baja` · `/reactivar` · `/restablecer` · `/unificar/{destinoId}` | permiso `producto.gestionar` | Baja, reactivar, volver a los datos estándar y juntar una repetida con otra. |
| `GET` · `POST` | `/marcas` · `/fabricantes` | JWT + empresa · permiso `producto.gestionar` | Lista (`soloActivas` · `soloActivos`) con cuántos artículos tiene cada uno; crea uno. |
| `GET` · `PUT` · `DELETE` | `/marcas/{id}` · `/fabricantes/{id}` | JWT + empresa · permiso `producto.gestionar` | Ficha; cambiar el nombre lo cambia en los artículos; solo se elimina sin uso. |
| `GET` | `/marcas/{id}/articulos` · `/fabricantes/{id}/articulos` | JWT + empresa | Sus artículos. |
| `POST` | `/marcas/{id}/…` · `/fabricantes/{id}/…`: `baja`, `reactivar`, `unificar/{destinoId}` | permiso `producto.gestionar` | Baja, reactivar y juntar una repetida con otra. |
| `GET` · `POST` | `/codigos-mercancia` | JWT + empresa · permiso `producto.gestionar` | Busca por las primeras cifras o por palabras de la descripción (`texto`, `soloEnUso`, `limite`, 500 como mucho); crea uno. |
| `GET` · `PUT` · `DELETE` | `/codigos-mercancia/{id}` | JWT + empresa · permiso `producto.gestionar` | Ficha; cambiar las cifras las cambia en los artículos y las familias; solo se elimina sin uso. |
| `GET` | `/codigos-mercancia/{id}/uso` | JWT + empresa | Sus artículos, con lo que le falta a cada uno, y sus familias. |
| `POST` | `/codigos-mercancia/{id}/sustituir/{destinoId}` | permiso `producto.gestionar` | Pasa los artículos y las familias a otro; el primero deja de valer. |
| `GET` | `/codigos-mercancia/incompletos` | JWT + empresa | Artículos a los que les falta algo para poder declararlos. |
| `GET` | `/codigos-mercancia/comprobar` | JWT + empresa | Qué es un código para un artículo (`codigo`, `unidad`, `pesoNeto`): descripción, unidad suplementaria y cuántas salen. |
| `GET` | `/codigos-mercancia/unidades` | JWT + empresa | Las unidades suplementarias de la nomenclatura. |
| `POST` | `/codigos-mercancia/importar` | permiso `producto.gestionar` | Lee la nomenclatura en Base64: `contenidoBase64`, `anadirNuevos`, `anio` (es la completa de ese año) y `previsualizar`. |
| `POST` | `/precios-compra/modificar` | permiso `producto.gestionar` | Cambia los precios de compra de varios artículos (A5c): `condiciones`, `modo` (`Porcentaje`, `Importe`, `Descuentos`), `valor`, `valor2`, `desde`, `hasta`, `redondeo`, `costeFicha` y `previsualizar`. |
| `POST` | `/precios-compra/importar` | permiso `producto.gestionar` | Lee la tarifa de un proveedor en Base64 (A5c): `proveedorId`, `nombre`, `contenidoBase64`, `mapa`, `desde`, `hasta`, `divisa`, `anadirNuevos`, `costeFicha` y `previsualizar`. |
| `GET` · `POST` | `/mercancias-peligrosas` | JWT + empresa · permiso `producto.gestionar` | Busca por número ONU o por palabras de la designación (`texto`, `soloEnUso`, `soloActivas`, `limite`, 500 como mucho); da de alta una. |
| `GET` · `PUT` · `DELETE` | `/mercancias-peligrosas/{id}` | JWT + empresa · permiso `producto.gestionar` | Ficha; con `activa=false` deja de poderse elegir; solo se elimina sin artículos. |
| `GET` | `/mercancias-peligrosas/articulos` | JWT + empresa | Artículos peligrosos, cómo salen en la carta de porte y qué le falta a cada uno (`mercanciaId` = los de una entrada). |
| `GET` | `/mercancias-peligrosas/{id}/comprobar` | JWT + empresa | Cómo quedaría un artículo con ella (`regimen`, `nombreTecnico`, `cantidad`, `contaminante`, `unidad`, `pesoNeto`). |
| `POST` | `/mercancias-peligrosas/importar` | permiso `producto.gestionar` | Lee la Tabla A del ADR en Base64: `contenidoBase64`, `anadirNuevas`, `listaCompleta` (las que no vienen se dan de baja) y `previsualizar`. |
| `GET` | `/familias` | JWT + empresa | Familias en plano (con ruta completa y nivel). |
| `GET` | `/familias/arbol` | JWT + empresa | Árbol de familias (subfamilias anidadas). |
| `POST` | `/familias` | permiso `producto.gestionar` | Crea una familia o subfamilia. **201** |
| `PUT` | `/familias/{id}` | permiso `producto.gestionar` | Renombra, recoloca o (des)activa una familia. |
| `DELETE` | `/familias/{id}` | permiso `producto.gestionar` | Elimina una familia hoja sin artículos. **204** |

## Persistencia

Esquema **`catalogo`**, tablas `producto`, `familia`, `marca`, `fabricante`, `codigo_mercancia`, `mercancia_peligrosa`, `unidad_medida`, `unidad_articulo`, `codigo_barras_articulo` e `historico_precio` (más `imagen_articulo`, y `existencia_simple` y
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

## Cómo se declara cada tipo de IVA

La **clave de régimen** (listas L8A y L8B de la AEAT) y la **calificación** (S1, S2, N1, N2 o E1 a E6) con las que una operación va en los registros de
VERI*FACTU las da la clase del tipo:

| Clase | Entregas de bienes | Servicios |
|---|---|---|
| Ordinario, importación | 01 · S1 (18 · S1 si la empresa está en recargo de equivalencia) | igual |
| Exento | 01 · E1 | igual |
| No sujeto | 01 · N1 | igual |
| Inversión del sujeto pasivo | 01 · S2 | igual |
| Intracomunitario | 01 · E5 | 01 · N2 |
| Exportación | 02 · E2 | 01 · N2 |
| Viajeros | 02 · E2 | igual |
| Bienes usados | 03 · S1 | igual |
| Agencias de viajes | 05 · S1 | igual |
| Oro de inversión | 04 · E6 | igual |
| Criterio de caja | 07 · S1 | igual |
| Agricultura (REAGP) | 19 · S1 | igual |
| Ventanilla única (OSS) | 17 · N2 | igual |
| IGIC | 01 · S1 | igual |

En **Tipos de IVA** se pueden cambiar en cada tipo («Clave de régimen» y «Calificación»; vacías = «Según clase»): por ejemplo, la 11 para el alquiler de
locales. Solo se admiten combinaciones que admite la AEAT (`tipoiva.clave_regimen`, `tipoiva.calificacion`, `tipoiva.claves_incompatibles`). No están la
06 (grupo de entidades), la 14 (certificaciones de obra) ni la 20 (régimen simplificado), que requieren datos que la factura no lleva.
`GET /tipos-iva/claves` da las listas y las de cada clase.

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

- **Dimensiones** (alto/ancho/fondo, cm), **volumen** (dm³) y **peso** neto y bruto (kg).
- **Bulto**: la unidad en la que se transporta (ver abajo).
- **Mercancía peligrosa** (ADR): su entrada en la lista y cómo viaja (ver abajo).
- **Marca** y **fabricante**, de sus maestros (ver abajo). Los códigos de barras están en su propia lista, por unidad.
- **País de origen** (ISO-3166 alfa-2) y **código de mercancía** de la nomenclatura combinada (NC) o TARIC, con sus
  unidades suplementarias, para Intrastat, la aduana y el etiquetado (ver abajo).

Son campos del propio `Producto` (aditivos, se normalizan: país a ISO-2, textos recortados, valores no
positivos → nulos). Migración `ArticuloLogistica`. API: viajan en `DatosProducto`/`ProductoDto`
(mismo `POST`/`PUT /productos`). UI: pestaña **«Unidades y logística»** de la
ficha del artículo. Tests: unitarios de normalización e integración de alta y relectura.

### Marcas y fabricantes (A7c1)

Dos maestros del grupo (`/marcas` y `/fabricantes`, área Maestros → Artículos). La marca es el nombre comercial con el que se vende; el
fabricante, quien responde del producto. Hasta A7c1 eran texto libre en la ficha y la misma marca acababa escrita de varias formas.

- **Marca**: nombre, otras formas de escribirla (`sinonimos`), su fabricante, si es propia, web y observaciones.
- **Fabricante**: nombre, otras formas, NIF, domicilio, teléfono, correo, web y, si está fuera de la UE, su responsable en la
  Unión. `datosPendientes` dice qué falta para poder vender a distancia sus artículos: el Reglamento (UE) 2023/988 (art. 19) pide
  el nombre, la dirección postal y una dirección electrónica del fabricante, y los del responsable si no está establecido en la UE.
- **Se escriben o se eligen**. En la ficha del artículo, en una importación o por la API basta el nombre: se busca sin distinguir
  mayúsculas, acentos ni espacios de más, también entre los sinónimos (los signos sí cuentan: «Coca Cola» y «Coca-Cola» son dos
  hasta que se unifican), y si no existe se crea al guardar el artículo. `marcaId`/`fabricanteId` mandan si se envían y cambian.
- El artículo que recibe una marca y no tiene fabricante **toma el de la marca**; en la ficha se propone al escribirla. Cambiar
  después el fabricante de la marca no toca los artículos que ya lo tienen: se puede fabricar en otro sitio.
- **Cambiar el nombre lo cambia en los artículos**, que guardan el id y el nombre. **Unificar** una repetida con otra pasa sus
  artículos (y sus marcas, si es un fabricante) y deja el nombre viejo como sinónimo, para que un fichero antiguo la encuentre.
- **Baja**: no se ofrece ni se puede poner en un artículo nuevo; los que la llevan la conservan. Solo se elimina sin uso
  (`marca.en_uso`, `fabricante.en_uso`).
- Las variantes siguen a su plantilla mientras lleven la misma.
- Filtran la lista de artículos, la de precios de venta (`marca`) y el cálculo de precios de una tarifa (`marcaId`).

La migración `MarcasYFabricantes` crea una marca y un fabricante por cada nombre distinto que hubiera en los artículos, con la
forma más usada, y enlaza cada marca con su fabricante si todos sus artículos que tienen uno llevan el mismo.

### Códigos de mercancía (A7c2)

Con el código de la nomenclatura combinada (NC, 8 cifras) o el TARIC (10) se declaran los artículos en Intrastat y en la aduana. Hasta A7c2 era
un texto libre en la ficha: valía cualquier cosa y nada decía si seguía vigente ni en qué se declara. Ahora hay un maestro del grupo
(`/codigos-mercancia`, área Maestros → Artículos).

- **Cada código** lleva descripción, **unidad suplementaria** (la que pide la nomenclatura además de los kilos: piezas, litros, pares…,
  `UnidadesSuplementarias`), último día en que vale y observaciones. Se escribe con espacios, con puntos o seguido, y se guarda sin ellos.
- **En el artículo y en la familia** se escribe o se busca por sus primeras cifras o por palabras de la descripción. El que no está se da de
  alta al guardar; un TARIC toma la descripción y la unidad de su código de 8 cifras. No se puede poner uno caducado
  (`mercancia.caducada`) ni algo que no sea un código (`mercancia.codigo_no_valido`); lo que ya llevara el artículo se conserva.
- **Unidades suplementarias por unidad del artículo** (`factorSuplementario`). Se calculan si salen de su unidad (un artículo que se cuenta en
  unidades y se declara en p/st, en docenas y en pares, en metros…) o de su peso neto (gramos, quilates); si no (los litros de una botella, el
  alcohol puro), se escriben. Lo escrito manda. Al cambiar a un código que se cuenta en otra unidad, se quita.
- **Artículos incompletos**: las mercancías de alta que se compran o se venden y a las que les falta el código, el peso neto, el país de
  origen o las unidades suplementarias, o que llevan un código caducado o no válido. De una plantilla se miran sus variantes, que
  siguen su código mientras lleven el mismo.
- **Importar la nomenclatura**: el Excel con la estructura de la NC que publica cada año la Agencia Tributaria (unos 9 750 códigos, dos o
  tres segundos) o una lista propia en Excel o CSV con código, descripción y unidad. Enseña antes los nuevos, los que cambian y los que no se
  han podido leer. Si se dice que es **la completa de un año**, los códigos que no vienen dejan de valer el 31 de diciembre anterior, y se
  avisa de los que se están usando. Repetirla no cambia nada.
- **Sustituir** un código por otro pasa sus artículos y sus familias y lo deja caducado: es lo que toca cada enero con los que desaparecen.
  Solo se elimina sin uso (`mercancia.en_uso`).

La migración `CodigosMercancia` quita espacios y puntos de los códigos que ya había, da de alta los que lo son y deja como estaba lo que no
lo es: esos artículos salen en «Artículos incompletos». La declaración de Intrastat se hace en el módulo de Impuestos.

### Volumen y bulto (A7c3)

- **Volumen**: el de la unidad base se escribe o sale de sus medidas (alto × ancho × fondo). El de cada envase se escribe; si no, es lo que
  suma lo que contiene, que es el mínimo que puede ocupar.
- **Bulto** (`unidadBulto`): en cuál de sus unidades se transporta. Una de ellas es un bulto en la carta de porte. Mientras no se
  elija, la de venta. Si se cambia el nombre de la unidad, la sigue; si se quita, vuelve a ser la de venta.

### Mercancías peligrosas (A7c3)

Maestro del grupo (`/mercancias-peligrosas`, área Maestros → Artículos) con las entradas de la lista del ADR (la Tabla A del capítulo 3.2):
número ONU, designación oficial de transporte, clase, código de clasificación, grupo de embalaje, etiquetas, categoría de transporte,
restricción en túneles, cantidad limitada, disposiciones especiales y número de peligro. Un mismo número ONU tiene varias, según el
grupo de embalaje.

- **El ERP no trae la lista puesta**: cambia cada dos años (los impares) y tiene que ser la oficial. Se importa la Tabla A que publica
  el Ministerio de Transportes en Excel, que se reconoce por el número que lleva cada columna, (1), (2), (3a)…, o una lista propia con
  títulos. Enseña antes las nuevas, las que cambian, las filas que no se han podido leer y cuántas están prohibidas o fuera del ADR. Si
  se dice que es **la completa**, las que no vienen se dan de baja y se avisa de las que se están usando. Lo escrito a mano (medida,
  observaciones) se conserva. También se pueden dar de alta una a una.
- **En el artículo** se busca por el número ONU o por la designación y se dice:
  - **cómo se transporta** (`adrRegimen`): ADR completo; en cantidad limitada (LQ), solo si la entrada la admite; o exento por la disposición
    especial 375, solo si la tiene (los contaminantes UN 3077 y 3082 en envases de hasta 5 litros o 5 kilos);
  - el **nombre técnico** de lo que contiene, si la designación lo pide (las N.E.P. y las que llevan la disposición 274);
  - los **litros o kilos** por unidad, que se calculan si se cuenta en litros o en kilos o tiene peso neto, y si no se escriben;
  - si además es **peligrosa para el medio ambiente**.
- La ficha enseña **la descripción que sale en la carta de porte**, en el orden que pide el ADR: `UN 3082 SUSTANCIA LÍQUIDA PELIGROSA PARA EL
  MEDIO AMBIENTE, N.E.P. (oxicloruro de cobre), 9, III, (-)`.
- **Artículos peligrosos** los reúne todos con lo que le falta a cada uno. Las variantes siguen a su plantilla mientras lleven la misma.
- **Exención por cantidad** (1.1.3.6): cada litro o kilo cuenta según su categoría de transporte (×50 o ×20 la 1, ×3 la 2, ×1 la 3; la 4 no
  cuenta y la 0 no se exime nunca). Hasta 1 000 puntos por vehículo no hacen falta el certificado ADR del conductor ni los paneles naranja.
- Una entrada de baja no se puede poner en un artículo (`peligrosa.de_baja`); los que la llevan la conservan. Solo se elimina sin
  artículos (`peligrosa.en_uso`).

Migración `MercanciasPeligrosas`. El programa ayuda a llevar los datos; clasificar un producto le corresponde al fabricante, en la
sección 14 de su ficha de datos de seguridad.

## Características (A4b)

Lo que se anota de un artículo y no tiene un campo propio: color, calibre, variedad, certificado, gramaje, fecha de edición. Son un
maestro del grupo (`caracteristica`), con nombre único sin distinguir mayúsculas ni acentos.

| Tipo | Qué guarda | Qué se define |
|---|---|---|
| Lista | Uno de sus valores, escrito como en la lista | Los valores, en su orden, y si admite otros nuevos al escribirlos en un artículo |
| Número | Un número, con coma o punto al escribirlo | Unidad, decimales, mínimo y máximo |
| Texto | Hasta 200 caracteres | — |
| Sí o no | Sí / No | — |
| Fecha | Un día | — |

**Por familia.** Cada familia añade las suyas, en su orden, y dice cuáles son obligatorias. Las subfamilias llevan primero las de
arriba y después las propias, y pueden cambiar si una heredada es obligatoria. `FamiliaDto` trae las propias (`caracteristicas`) y
las que llevan sus artículos (`caracteristicasEfectivas`).

**Por artículo, con fecha.** `caracteristica_articulo` guarda el valor **desde** un día; vale hoy el último que ya ha empezado.
Cambiarlo no borra el anterior: queda en el histórico, que se puede corregir entero. Un artículo puede tener también
características que su familia no lleva.

- `GET /productos/{id}/caracteristicas`: las de su familia, las suyas y las que distinguen a sus variantes, con su histórico.
- `PUT /productos/{id}/caracteristicas` `{ desde?, valores: [{ caracteristicaId, valor }] }`: cambia las que se envían; un valor
  vacío lo quita. Si falta una obligatoria responde `caracteristica.obligatoria`.
- `PUT /productos/{id}/caracteristicas/{caracteristicaId}` `{ valores: [{ desde, valor }] }`: sustituye el histórico.
- Una variante no cambia aquí lo que la distingue (`caracteristica.de_variante`) y su plantilla no lo tiene
  (`caracteristica.de_variantes`). Al crearla, copia los demás valores que tiene hoy la plantilla.

**El maestro.** `GET/POST/PUT/DELETE /caracteristicas`, `/{id}/uso` (familias y artículos por valor) y `/{id}/articulos` (quién
tiene valor hoy). Con valores en artículos no cambia de tipo (`caracteristica.tipo_en_uso`) ni se quita un valor que tengan
(`caracteristica.valor_en_uso`): `POST /{id}/valores/cambiar` `{ de, a }` lo cambia en los artículos, su histórico y las variantes
(también en su nombre, si es el automático); si el nuevo ya está en la lista, los dos quedan en uno. En uso no se elimina
(`caracteristica.en_uso`): se da de baja, no se ofrece ni se exige, y quien la tiene la conserva.

**Buscar.** `GET /productos/buscar?caracteristica=…`, repetido para pedir varias: `id` (tiene valor), `id:Rojo` (en un texto, que lo
contenga) o `id:10..20` (número o fecha; un extremo puede faltar). Mira el valor de hoy y lo que distingue a las variantes. En la
lista de artículos, la característica elegida se ve como columna, se filtra por su valor y se recuerda en el navegador.

Pantallas: «Características» (Artículos), pestaña «Características» de la familia y del artículo. La interfaz clásica abre la misma
ficha. Migración `CaracteristicasCompletas`: los atributos de las variantes que ya había, que eran texto libre, quedan enlazados con
la característica que se llama igual (se da de alta si no la hay) y sus valores entran en la lista; dos características con el mismo
nombre se distinguen con «(2)». Tests: `CaracteristicaTests`, `CaracteristicasCompletasTests`, `caracteristicas.test.tsx`.

## Cuentas contables por empresa (A3b)

Un artículo o una familia tiene sus cuentas **en cada empresa** del grupo (`cuenta_articulo`: el catálogo es del
grupo, el plan contable es de la empresa). Ventas, devoluciones de ventas, compras y devoluciones de compras tienen una
cuenta general y las que hagan falta para un **tipo de cliente o proveedor** (p. ej. libros: `700`, y `70001` para la
Administración pública). **Existencias** y **variación de existencias** (A3c1) tienen una sola: son las de la
[regularización de existencias](contabilidad.md#regularización-de-existencias-a3c1). La de **consumo interno** (A3c2a) también:
es la del gasto de lo que la propia empresa consume, y sin ella (ni la de la familia) el consumo no se contabiliza.

- **Se heredan** al contabilizar, no se copian: una variante usa las de su plantilla, un artículo las de su familia y una
  familia las de la que cuelga. Cambiar la de la familia cambia el siguiente asiento de todos sus artículos.
- Sin cuenta de devoluciones se usa la de la venta o la compra.
- Sin cuenta de existencias se usa la de la **clase** del artículo (mercadería `300`, materia prima `310`, producto terminado
  `350`…) y, sin la de variación, la que el PGC empareja con la de existencias. La variación de una familia de más arriba no
  se hereda si hay una cuenta de existencias más cerca: era para otra cuenta.
- Valen las cuentas del plan, las subcuentas de las suyas y las del PGC, que se dan de alta al contabilizar: grupo 7 en
  ventas; 6, 2 (inmovilizado) o 3 en compras; 3, menos la 39, en existencias; 61 o 71 en su variación, y 6, menos la 61, en consumo interno. Errores 400:
  `cuenta_articulo.cuenta_invalida`, `.grupo_no_valido`, `.cuenta_inexistente`, `.repetida`, `.tipo_desconocido` y `.sin_tipo`.
- Los **tipos** se controlan como en el resto: renombrar uno lo cambia aquí, y no se elimina ni cambia de lado si alguna
  cuenta lo usa.
- Con las cuentas va el **centro de coste por defecto** (A3c2b), que se hereda igual y reparte las facturas y gastos que no
  indican centro. Ver [Centros de coste](centros-coste.md#reparto-por-artículos-a3c2b).
- El orden completo frente a la cuenta del proveedor y las reglas está en
  [Contabilidad · Qué cuenta lleva cada línea](contabilidad.md#qué-cuenta-lleva-cada-línea-a3b).

| Método | Ruta | Permiso | Descripción |
|---|---|---|---|
| `GET` | `/productos/{id}/cuentas`, `/familias/{id}/cuentas` | `producto.leer` | `cuentas` propias y `heredadas`, con su `origen`, y `centroCoste` propio y `centroHeredado` |
| `PUT` | `/productos/{id}/cuentas`, `/familias/{id}/cuentas` | `producto.gestionar` | `{ cuentas: [{ uso, tipoTercero, cuenta }], centroCosteId }`. Lo que no se manda no cambia; `cuentas` sustituye el juego completo |
| `GET` | `/familias/cuentas` | `producto.leer` | Las propias de todas las familias, para el árbol |

**Pantallas.** Pestaña **«Contabilidad»** de la ficha del artículo y las mismas cuentas en la ficha de la familia (React),
con la que se usa en cada caso y de quién se hereda. En la clásica, la ficha de familia lleva las cuatro generales y enseña
las que van por tipo, que se conservan al guardar.

**Migración** `CuentasArticulo`: crea la tabla con RLS por empresa y copia las cuentas que tuvieran las familias a cada
empresa del grupo, porque antes eran del grupo y **la contabilización no las usaba**. Solo pasan las que son cuentas (de 3 a
12 dígitos y de un grupo válido para su uso); las demás se descartan. Tests: `CuentasArticuloEndpointsTests`,
`AsientoDocumentoTests`.
