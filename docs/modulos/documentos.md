# Módulo Documentos

Generación del **PDF** de facturas y **envío por correo**. No tiene persistencia propia: compone la
factura (Facturación) y los datos del emisor (Organización).

## PDF

`GET /facturas/{id}/pdf` devuelve el PDF de la factura. Se genera con **QuestPDF** (licencia
Community). El importe se formatea en español (coma decimal) sin depender de la cultura instalada.

La factura A4 lleva el contenido obligatorio del RD 1619/2012, que calcula
`Facturacion/Aplicacion/ContenidoLegalFactura.cs`:

- título según el tipo («Factura», «Factura rectificativa»); «ANULADA» y su motivo si se anuló;
- el **QR tributario** arriba y en el centro, antes que el contenido, de 32 mm sin contar su margen blanco (la Orden HAC/1177/2024 pide
  entre 30 y 40), y solo en la primera página;
- número, fecha de expedición y, si difiere, **fecha de la operación**;
- emisor y destinatario con NIF y **domicilio** (calle; CP, población y provincia; país si no es España);
- en la rectificativa, la **factura que rectifica** (número y fecha), el **motivo** y la modalidad;
- líneas con cantidad, precio, **descuento** (si alguna lo lleva), % de IVA y base;
- **cuadro de impuestos**: base, % y cuota de cada tipo de IVA y, si hay, de recargo de equivalencia;
- totales (base, IVA, recargo, retención y total), observaciones y mención fiscal.

Ningún PDF usa ligaduras tipográficas (`PlantillaImpreso.Legible`): así el texto que se copia o se
lee del PDF sale entero. `FacturaImpresaLegalTests` comprueba el texto del PDF real.

## Aspecto de los impresos

Todos comparten el mismo aspecto, que vive en `PlantillaImpreso` (y la tabla de líneas de los documentos de venta, en `LineasImpreso`):
presupuesto, pedido, albarán, factura, recibo de compensación y autofactura, carta de porte y DeCA, liquidación de comisiones, mandato
SEPA, listados, fichas y catálogo.

- **Negro y grises.** El color solo sale si la empresa ha elegido uno, y solo en su nombre, el número del documento, las rayas
  principales y el total. Uno demasiado claro para leerse en papel blanco se oscurece lo justo (contraste de 3 a 1).
- **Cabecera**: la empresa a la izquierda, el documento a la derecha con su número destacado y, en la factura y el DeCA, el código QR en
  el centro. De la segunda página en adelante, un renglón con la empresa y el documento.
- **Partes** (cliente, dirección de envío…) con su rótulo encima, y un **recuadro de datos** con lo demás: fechas, forma de pago,
  referencia, comercial, almacén, transporte. Lo que no se ha rellenado no sale.
- **Líneas**: el documento del que sale cada grupo va con su primera línea, nunca solo al pie de una página, y una línea de varios
  renglones no se parte.
- **Final**: el cuadro de impuestos a la izquierda y las sumas a la derecha, siempre en la misma página.
- **Pie**: el texto de la empresa y el número de página. Al imprimir varios documentos en un PDF, cada uno numera las suyas.

El ticket (rollo de 80 mm) va entero en negro, que es lo que imprime bien una impresora térmica. Empieza por el QR tributario y, si la
empresa no tiene logotipo, lleva una cesta. La caja de la interfaz clásica lo manda a la impresora sin pasar por el PDF: pide el código a
`GET /facturas/{id}/qr` (la imagen, su rótulo y su leyenda; 204 si la empresa está en el SII) y, si no llega, avisa y no imprime un
ticket sin él.

### Lo que elige la empresa

En la ficha de la empresa: **logotipo** (PNG de 512 KB como mucho), **color** (sin marcar la casilla, ninguno), razón social,
**dirección** y **contacto** (teléfono, web, correo), y un **texto de pie** (condiciones, agradecimiento). Sin texto de pie sale «Core
Evolution» y la razón social. La migración `ImpresosSinColorImpuesto` quita a las empresas el azul que la pantalla clásica guardaba
aunque no se hubiera elegido.

Se configura con `PUT /empresas/actual/plantilla` (permiso `empresa.ajustes`); el logotipo viaja en
Base64 (cadena vacía = quitarlo, ausente = no tocarlo) y se valida que sea PNG y no exceda el tamaño.
El validador del dominio (`Empresa.EstablecerPlantillaDocumento`) rechaza colores mal formados y logos
que no sean PNG. Los datos se exponen en `EmpresaDto` (con dirección, contacto, color,
pie y logo) y `GET /empresas/actual` los devuelve para previsualizar.

Además de la factura, se generan e imprimen/envían el **presupuesto**, la **carta de porte**, el
**pedido de venta** (confirmación de pedido, importes base; el IVA se liquida al facturar) y el
**albarán de venta** (nota de entrega, con hueco de «recibí conforme»).

### Cabecera de gestión en el pedido de venta y herencia (Inc ALB2)

El **pedido de venta** es el origen del ciclo y lleva su propia cabecera de gestión: comercial, almacén
previsto de salida (`AlmacenId` + `AlmacenNombre`), dirección de envío, expedición (`Incoterm`,
`TransportistaId` + `TransportistaNombre`, `Portes`), centro de coste y observaciones. Se fija al crear el
pedido (`POST /pedidos-venta`) con los campos opcionales del comando, con los métodos de dominio
`PedidoVenta.EstablecerComercial` / `EstablecerEnvio` / `EstablecerExpedicion` / `EstablecerCentroCoste` /
`EstablecerObservaciones`.

**Herencia pedido → albarán → factura.** El albarán hereda del pedido **cada campo que la entrega no
indique** (`comando.X ?? pedido.X`); la factura hereda del pedido la cabecera de gestión al facturarse
(`FacturarPedidoVenta` traslada comercial, almacén, dirección, expedición, centro de coste y observaciones
al `EmitirFacturaComando`, que resuelve los nombres a partir de los IDs). Así el dato se captura una vez en
el pedido y fluye al resto de documentos, sin volver a teclearlo.

### Cargos/abonos de documento en el pedido de venta (Inc DOC1)

El pedido de venta admite **cargos y abonos de documento** (portes, suplidos, comisiones, descuentos
globales): cada uno con **concepto**, **valor** (importe fijo o **%** sobre el neto de las líneas), **código
de IVA**, y las marcas **porcentaje** y **abono** (resta). Se fijan al crear el pedido (`POST /pedidos-venta`,
campo `Cargos`) con `PedidoVenta.EstablecerCargos` (valida concepto, valor ≥ 0 y % ≤ 100). Entran en el
**total del pedido** (`TotalCargos` + neto de líneas = `Total`).

**Herencia al facturar.** `FacturarPedidoVenta` traslada los cargos del pedido a `EmitirFacturaComando.Cargos`,
y la factura **los expande a líneas con su IVA** usando la misma maquinaria que los cargos de factura y los
**cargos/abonos por defecto** de la empresa (Inc P7/P13), que se suman. Así los portes/descuentos pactados en
el pedido entran en base, IVA, total y contabilización de la factura, sin volver a teclearlos. (El albarán no
lleva cargos: es una nota de entrega sin importes. En compras la factura es un gasto vía `IContabilizador`, por
lo que sus cargos de documento quedan como mejora de esa vía.)

### Cabecera de gestión y logística del albarán de venta (Inc ALB1)

El albarán de entrega lleva su propia **cabecera de gestión y logística**, que la factura hereda al
facturarse. Son dimensiones **informativas**: no alteran importes ni movimientos de stock. Se fijan en la
propia entrega (`POST /pedidos-venta/{id}/entregar`) con los campos opcionales del comando:

| Bloque | Campos |
|---|---|
| Comercial | `ComercialId`, `ComercialNombre` (snapshot) |
| Envío | `AlmacenId` + `AlmacenNombre` (almacén de salida), `DireccionEnvio` (lugar de entrega si difiere del fiscal) |
| Expedición | `Incoterm` (Incoterms 2020; se descarta si no es válido), `TransportistaId` + `TransportistaNombre`, `Portes` (`NoAplica`/`Pagados`/`Debidos`) |
| Transporte físico | `Matricula`, `Conductor`, `FechaSalida`, `FechaLlegada` |
| Analítica | `CentroCosteId` |
| Notas | `Observaciones` |

Los métodos de dominio son `AlbaranVenta.EstablecerComercial` / `EstablecerEnvio` / `EstablecerExpedicion`
/ `EstablecerTransporte` / `EstablecerCentroCoste` / `EstablecerObservaciones`, equivalentes a los de la
factura más el bloque de transporte físico (matrícula/conductor/fechas), que es propio del albarán. El PDF
del albarán imprime un bloque **«Envío y transporte»** solo con los campos informados. Todos los campos son
opcionales; una entrega sin cabecera deja las dimensiones vacías (`Portes = NoAplica`). Desde V1a1 se pueden cambiar
después, mientras quede algo por facturar, junto con los bultos, el peso y las notas internas (ver `ventas.md`).

## Correo

`POST /…/enviar` envía el documento con el PDF adjunto.

- **Con `{ "email": "..." }`:** se envía a lo escrito, uno o varios separados por comas, después de
  validarlos.
- **Sin email (o sin cuerpo):** se envía a los emails que la ficha del cliente recomienda para ese
  documento. `GET /…/destinatarios` los lista (ver *Contacto del tercero* en `terceros.md`).

El envío es **real por
SMTP** cuando hay configuración (sección `Correo`); si no la hay, se usa un **stub** que registra en el
log. Ambos comparten el puerto `IServicioCorreo`, así que el resto del sistema no cambia.

Configuración (sección `Correo`, p. ej. en `appsettings`/variables de entorno):

| Clave | Descripción |
|---|---|
| `Host` | Servidor SMTP. **Si está vacío, se usa el stub.** |
| `Puerto` | Puerto (por defecto 587). |
| `Usuario` / `Clave` | Credenciales (opcionales; si no hay usuario, se envía sin autenticar). |
| `Desde` / `Nombre` | Remitente y nombre mostrado. |
| `Seguridad` | `starttls` (por defecto) o `ssl` activan TLS; `ninguna` lo desactiva. |

Implementado con `System.Net.Mail` (sin dependencias externas).

## API

| Método | Ruta | Auth | Descripción |
|---|---|---|---|
| `GET` | `/facturas/{id}/pdf` | permiso `factura.leer` | Descarga el PDF. |
| `POST` | `/facturas/{id}/enviar` | permiso `factura.leer` | Envía la factura por correo. |
| `GET` | `/presupuestos/{id}/pdf` · `POST /…/enviar` | `factura.leer` | PDF / correo del presupuesto. |
| `GET` | `/pedidos-venta/{id}/pdf` · `POST /…/enviar` | `factura.leer` | PDF / correo del pedido de venta. |
| `GET` | `/albaranes-venta/{id}/pdf?valorado=` · `POST /…/enviar` | `factura.leer` | PDF / correo del albarán, con precios o sin ellos según su cliente o lo que se pida. |
| `PUT` | `/empresas/actual/plantilla` | permiso `empresa.ajustes` | Configura la plantilla (logo, color, contacto, pie). |

## Puertos

- `IGeneradorPdfFactura` / `IGeneradorPdfPresupuesto` / `IGeneradorPdfCartaPorte` /
  `IGeneradorPdfPedidoVenta` / `IGeneradorPdfAlbaranVenta` → implementados con QuestPDF.
- `IGeneradorPdfFicha` (T7e2a): plantilla genérica de **ficha imprimible** para cualquier módulo. `GenerarPdfFicha`
  recibe una `FichaPdf` (título, subtítulo, datos etiqueta–valor, avisos con tono, cifras en recuadros y secciones
  en tabla con totales y nota), valida que cada sección tenga columnas y no pase del máximo de filas de los
  informes, y la imprime en A4 vertical con el emisor de la empresa activa. `GenerarPdfFicha.Slug` da el texto
  para el nombre del archivo. La usa la ficha de situación de clientes y proveedores.
  - **Libro de fichas** (T7e3a): `LibroAsync` imprime varias fichas en un PDF (`LibroFichasPdf`: título,
    subtítulo, fichas, una por página o seguidas con una línea entre ellas, nombre de archivo y texto si no hay
    ninguna). Cada ficha lleva una banda con su título; `Validar` pide título, como mucho `MaximoFichas` (2.000)
    y que la suma de filas no pase del máximo de los informes. Lo usa el detalle de datos de terceros.
  - Las columnas de las secciones respetan el `Peso` de `InformePdfColumna` (sin él, 1,1 las numéricas y 1,8 las de
    texto).
- `IGeneradorPdfEtiquetas` (T7e3b): **hojas A4 de etiquetas adhesivas**. `GenerarPdfEtiquetas` recibe
  `HojasEtiquetasPdf` (título, `FormatoEtiquetas`, las líneas de cada etiqueta, posición de inicio y nombre de
  archivo) y valida el formato (debe caber en el A4), la posición (dentro de la hoja) y el máximo de 5.000.
  `FormatosEtiquetas` trae los formatos habituales (70×37, 70×42,3, 63,5×38,1, 105×37, 99,1×38,1 y 99,1×67,7 mm)
  con sus márgenes. QuestPDF coloca cada etiqueta en su celda en milímetros; la página se define como 210×297 mm
  exactos (`PageSizes.A4` redondea a 595×842 pt y una rejilla que ocupa todo el ancho no cabría). La primera línea
  va en negrita y el texto se reduce si no cabe.
  - **Etiquetas de artículos** (A8c): las líneas pueden ser un `EtiquetaArticuloPdf` (nombre, código, precio, lote y un `CodigoDeBarrasPdf`),
    en las hojas y rollos de `FormatosEtiquetas.DeArticulo` o en un rollo de cualquier medida; en rollo, cada etiqueta es una página.
    `Muestra` da la primera en PNG.
- `CodigoDeBarrasPdf` (A8c): barras y huecos de un EAN-13, EAN-8, UPC-A, ITF-14 o Code 128 (y GS1-128) en módulos, con los blancos que manda
  cada norma y su ancho mínimo. Se dibuja en vectores, así que no pierde nitidez.
- `IGeneradorPdfCatalogo` (A8c): catálogo con fotos en dos columnas, tres o lista, con portada y una banda por familia (`CatalogoPdf`).
- `GenerarPdfInforme` (informes tabulares en A4 apaisado): cada `InformePdfColumna` puede llevar un `Peso` (ancho
  relativo); sin él, las numéricas pesan 1,1 y las de texto 2 (T7e2b, para que el código sea estrecho y el cliente
  ancho en el informe de riesgo).
- `IServicioCorreo` → SMTP real (`System.Net.Mail`) si está configurado; si no, stub de log.
- Lectura de pedidos/albaranes de venta por `IConsultaPedidosVenta` / `IConsultaAlbaranesVenta`
  (Facturación).

## Tests

- **Integración**: descarga del PDF (200, `application/pdf`, cabecera `%PDF`) y envío por correo (204);
  guardar y releer la plantilla con logo, color inválido rechazado, y generación del PDF con la
  plantilla aplicada. `ImpresosTests` mira el PDF real: que sin color elegido no haya ninguna letra en color, dónde y de qué tamaño va el
  QR, la segunda página, los datos del cliente y los cargos del pedido, y la numeración al imprimir varios.
- **Unitarios** (Organización): validación de la plantilla en el dominio (color hex, logo PNG, tamaño
  máximo, quitar logo con array vacío, null no toca el logo existente).
