# Módulo Recepción: buzón de facturas

Las facturas de los proveedores llegan por **correo** o se **suben**, el programa las **lee**, propone la
**factura de compra** casada con sus albaranes y pedidos, y quien tiene permiso la revisa con el documento
a la vista y la **registra**. Multiempresa: todo lleva `empresa_id`, con filtro global y RLS.

## Situaciones (`FacturaRecibida`)

| En pantalla | Estado | Qué significa |
|---|---|---|
| **Pendiente** | `Recibida`, `Validada` | Espera a registrarse. `Validada` solo se usa en la interfaz clásica. |
| **Registrada** | `Contabilizada` | Tiene su factura de compra (`gasto_id`), que lleva el documento adjunto. |
| **Rechazada** | `Rechazada` | No se registra: consta el motivo, quién y cuándo. |

- Una rechazada **vuelve a pendiente** con «Volver a pendiente».
- Si la factura de compra se **anula**, su documento vuelve a pendiente (`OrigenGastoRecepcion`).
- El **mismo documento no entra dos veces** (huella SHA-256 del fichero): por correo se omite; al subirlo,
  409 `recepcion.repetida`.

## Lectura del documento

| Formato | Qué se lee |
|---|---|
| Facturae 3.x (firmada o no) | Todo: emisor, destinatario, líneas, impuestos, retención, vencimientos, referencias a pedidos y albaranes. Un lote da una factura recibida por cada una. |
| UBL 2.1 (factura y abono) y CII | Lo mismo. |
| PDF Factur-X / ZUGFeRD | La factura electrónica que lleva dentro. |
| PDF con texto | NIF, nombre y domicilio del emisor (si es una sociedad), número, fechas, bases, cuotas, retención, total, cuenta y vencimientos. Los importes solo se proponen si **cuadran** entre sí. |
| PDF escaneado, imagen | Nada: se registra a la vista del documento. |

Un XML y su PDF son **un solo documento** con dos archivos. No hay reconocimiento óptico (OCR) ni se
descifran los códigos QR de las imágenes.

El **proveedor** se reconoce por su NIF y, si el documento no lo dice, por el correo que la envía (si es de
un solo proveedor o si todo lo que ha enviado se ha registrado al mismo).

## Propuesta y registro

`GET /recepcion/facturas/{id}/propuesta` (`PropuestaDeRecibida`, en Compras) devuelve la factura de compra
como quedaría:

- **Casación** (`CasacionDeRecibida`): los albaranes y pedidos que el documento cita (por el número del
  proveedor o el propio) y, si no cita ninguno, los que suman su importe. Si hay **varias** combinaciones
  que lo suman, no se elige y se avisa.
- **Líneas**: el documento manda en cantidades y precios; sus líneas se enlazan con las recibidas por artículo
  (código, código de barras, referencia del proveedor) o por descripción. Una línea puede reunir varias del
  albarán; lo facturado de más va en una línea sin albarán. Lo que no coincide se muestra en «Diferencias
  con los albaranes y pedidos».
- **Impuestos**: las cuotas del documento, si difieren de las calculadas en menos de 1 €.
- **Rectificativas**: propone la factura que corrige.
- **Avisos**: factura ya registrada, destinatario con otro NIF o sin NIF, cuenta de pago que no consta en
  la ficha del proveedor, varios albaranes posibles.
- **Proveedor sin ficha**: propone sus datos para darlo de alta sin salir de la pantalla.

`POST /recepcion/facturas/{id}/registrar` lleva el mismo cuerpo que `POST /compras/facturas` y pasa por sus
mismas reglas (duplicados, periodos cerrados, aprobaciones por niveles). El documento queda adjunto a la
factura. Una factura que ya estaba registrada se **vincula** con «Vincular a factura».

## Buzón de correo

Cada empresa configura el suyo en **Buzón de facturas › Buzón de correo** (permiso `empresa.ajustes`):
servidor IMAP, seguridad (SSL/TLS o STARTTLS), usuario, contraseña, carpeta, carpeta a la que mover los
procesados, intervalo (1 a 1.440 minutos) y **responsable**.

- La contraseña se guarda **cifrada** y no se devuelve nunca. Al cambiar de servidor hay que indicarla de
  nuevo. Gmail exige una **contraseña de aplicación**; Microsoft 365 solo admite OAuth, que no está
  soportado (reenvía a un buzón con contraseña).
- El certificado del servidor debe ser válido, de su nombre y de una autoridad reconocida. Si no se puede
  consultar si está revocado, se admite.
- `ServicioBuzonProveedores` revisa cada buzón a su intervalo; «Revisar buzón» lo hace en el momento. Hasta
  200 correos por revisión; el resto, en la siguiente. Un correo se marca como leído y se mueve **después**
  de guardar sus documentos.
- Se recogen los PDF, XML y XSIG adjuntos o dentro del cuerpo, los de los correos reenviados como adjunto,
  los de un **ZIP** (hasta 100 documentos y 50 MB descomprimido) y los de un `winmail.dat` de Outlook. Las
  imágenes, si son adjuntas y pasan de 60 KB. Lo que puede ser una factura y no se puede leer (ZIP con
  contraseña, Word, Excel…) consta como no recogido.
- El responsable recibe un **aviso interno** de las facturas recibidas, de lo no recogido y, tras tres
  revisiones fallidas seguidas, de que no hay conexión.

La sección `BuzonProveedores` de `appsettings.json` es la configuración **anterior**, de un único buzón por
servidor. Si está activa, al arrancar se pasa una sola vez a la empresa que indica; después solo cuenta la
de la aplicación.

## API

| Método | Ruta | Permiso | Descripción |
|---|---|---|---|
| `GET` | `/recepcion/facturas?estado=` | `recepcion.leer` | Lista sin paginar (interfaz clásica). |
| `GET` | `/recepcion/facturas/lista?situacion=&proveedorId=&desde=&hasta=&texto=` | `recepcion.leer` | Lista con filtros (hasta 500) y número de pendientes. |
| `GET` | `/recepcion/facturas/{id}` | `recepcion.leer` | El documento, con lo leído y sus archivos. |
| `GET` | `/recepcion/facturas/{id}/documento`, `/archivos/{archivoId}` | `recepcion.leer` | Descarga. |
| `POST` | `/recepcion/facturas` | `recepcion.gestionar` | Subida: `{nombreArchivo, contenidoBase64}`. **201** |
| `GET` | `/recepcion/facturas/{id}/propuesta?proveedorId=` | `recepcion.contabilizar` | La factura de compra propuesta. |
| `POST` | `/recepcion/facturas/{id}/registrar` | `recepcion.contabilizar` y `gasto.gestionar` | Registra la factura de compra. **201** |
| `POST` | `/recepcion/facturas/{id}/vincular` | `recepcion.contabilizar` | `{gastoId}`: la une a una factura ya registrada. |
| `POST` | `/recepcion/facturas/{id}/rechazar` | `recepcion.gestionar` | `{motivo}`. |
| `POST` | `/recepcion/facturas/{id}/recuperar` | `recepcion.gestionar` | Una rechazada vuelve a pendiente. |
| `POST` | `/recepcion/facturas/{id}/validar`, `/contabilizar` | `recepcion.gestionar`, `recepcion.contabilizar` | Los dos pasos de la interfaz clásica. |
| `GET` | `/recepcion/buzon` | `recepcion.leer` | La configuración, sin la contraseña. |
| `PUT`, `DELETE` | `/recepcion/buzon` | `empresa.ajustes` | Configura o elimina el buzón. |
| `POST` | `/recepcion/buzon/probar` | `empresa.ajustes` | Prueba la conexión: correos en la carpeta. |
| `GET` | `/recepcion/buzon/responsables` | `empresa.ajustes` | Quién puede ser responsable. |
| `POST` | `/recepcion/buzon/procesar` | `recepcion.gestionar` | Revisa el buzón ahora. |

Lo que se descarga para verlo se abre como PDF, imagen o **texto plano**: un XML de un proveedor no se
abre nunca como página.

## Persistencia

Esquema `recepcion` (RLS por empresa):

- `factura_recibida`: el documento (`contenido`), su huella y su orden, lo leído (`leida`, `jsonb`), los
  datos del registro o del rechazo.
- `archivo_recibido`: los demás archivos del mismo documento.
- `buzon_correo`: uno por empresa. Se lee de todas las empresas solo para saber qué buzones tocan.

Migración `BuzonDeFacturas`.

## Pruebas

- **Unitarias** (`Recepcion.Tests`, `Compras.Tests`): lectores de cada formato, agrupación de archivos,
  reconocimiento del proveedor, ciclo de vida, revisión del buzón y casación.
- **Integración**: `BuzonFacturasEndpointsTests` (de la subida al asiento, con albaranes, diferencias,
  abonos, proveedor nuevo y separación por empresa), `AdjuntosDeCorreoTests`, `CertificadoBuzonTests`,
  `RecepcionEndpointsTests` (interfaz clásica).
- **React**: `recepcion.test.tsx`.
