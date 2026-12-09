# Módulo Documentos

Generación del **PDF** de facturas y **envío por correo**. No tiene persistencia propia: compone la
factura (Facturación) y los datos del emisor (Organización).

## PDF

`GET /facturas/{id}/pdf` devuelve el PDF de la factura (cabecera con la empresa emisora, datos del
cliente, líneas, base/IVA/IRPF y total). Se genera con **QuestPDF** (licencia Community). El importe
se formatea en español (coma decimal) sin depender de la cultura instalada.

## Plantilla de documentos (marca configurable por el usuario)

El aspecto de facturas, tickets y presupuestos es **configurable por el propio usuario** desde
*Ajustes → Plantilla de documentos*, sin tocar código. La empresa guarda: **logotipo** (PNG, máx.
512 KB), **color corporativo** (hex, aplicado a títulos, línea de cabecera de la tabla y total),
**dirección** y **datos de contacto** (teléfono, web, correo) que encabezan el documento, y un
**texto de pie** libre (condiciones, forma de pago, agradecimiento). Todo es opcional: cuando falta un
dato, el generador cae al comportamiento por defecto (razón social + NIF, cian de ALXOR, pie «ALXOR
Core»). La lógica común de pintado vive en `PlantillaImpreso` y la comparten los tres generadores.

Se configura con `PUT /empresas/actual/plantilla` (permiso `empresa.ajustes`); el logotipo viaja en
Base64 (cadena vacía = quitarlo, ausente = no tocarlo) y se valida que sea PNG y no exceda el tamaño.
El validador del dominio (`Empresa.EstablecerPlantillaDocumento`) rechaza colores mal formados y logos
que no sean PNG. Los datos se exponen en `EmpresaDto` (que ahora incluye dirección, contacto, color,
pie y logo) y `GET /empresas/actual` los devuelve para previsualizar.

Además de la factura, se generan e imprimen/envían el **presupuesto**, la **carta de porte**, el
**pedido de venta** (confirmación de pedido, importes base; el IVA se liquida al facturar) y el
**albarán de venta** (nota de entrega, sin importes, con hueco de «recibí conforme»). El cliente del
albarán se toma de su pedido de origen.

## Correo

`POST /…/enviar` con `{ "email": "..." }` envía el documento con el PDF adjunto. El envío es **real por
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
| `GET` | `/albaranes-venta/{id}/pdf` · `POST /…/enviar` | `factura.leer` | PDF / correo del albarán. |
| `PUT` | `/empresas/actual/plantilla` | permiso `empresa.ajustes` | Configura la plantilla (logo, color, contacto, pie). |

## Puertos

- `IGeneradorPdfFactura` / `IGeneradorPdfPresupuesto` / `IGeneradorPdfCartaPorte` /
  `IGeneradorPdfPedidoVenta` / `IGeneradorPdfAlbaranVenta` → implementados con QuestPDF.
- `IServicioCorreo` → SMTP real (`System.Net.Mail`) si está configurado; si no, stub de log.
- Lectura de pedidos/albaranes de venta por `IConsultaPedidosVenta` / `IConsultaAlbaranesVenta`
  (Facturación).

## Tests

- **Integración**: descarga del PDF (200, `application/pdf`, cabecera `%PDF`) y envío por correo (204);
  guardar y releer la plantilla con logo, color inválido rechazado, y generación del PDF con la
  plantilla aplicada.
- **Unitarios** (Organización): validación de la plantilla en el dominio (color hex, logo PNG, tamaño
  máximo, quitar logo con array vacío, null no toca el logo existente).
