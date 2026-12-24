# Portal de cliente (self-service)

Permite que cada cliente, sin usuario del ERP, consulte y descargue **sus propios documentos** (facturas,
pedidos, albaranes y presupuestos), vea su **estado de cuenta** (lo facturado y lo pendiente de pago) y
**haga pedidos** sobre su catálogo con sus precios (self-service B2B). No tiene persistencia propia:
reutiliza el catálogo y las tarifas de Catálogo, los pedidos de Facturación, los PDF de Documentos y la
cartera de Tesorería.

## Acceso acotado por cliente (seguridad)

El acceso se basa en un **token de portal** que la empresa emite para un cliente concreto:

- Es un JWT firmado con la misma clave que el resto, pero con el claim `cliente_id` y **un único
  permiso**, `portal.acceso`. No lleva los permisos del ERP, así que **no puede operar** el sistema:
  solo valen los endpoints `/portal/*`.
- Incluye `empresa_id`, de modo que el filtro multiempresa y la **RLS** acotan los datos al tenant.
- Caduca (por defecto a los 30 días; configurable al emitirlo).

Cada endpoint del portal, además del `empresa_id` del token, **vuelve a comprobar** que el documento
pertenece al `cliente_id` del token (defensa en profundidad): pedir el PDF de una factura de otro
cliente devuelve 404, y usar el token contra un endpoint del ERP devuelve 403.

## API

**Emisión (lado ERP)**

| Método | Ruta | Auth | Descripción |
|---|---|---|---|
| `POST` | `/clientes/{id}/portal/acceso` | `cliente.gestionar` | Emite el token y el enlace del portal (`{ DiasValidez? }`). |

Devuelve `{ token, expiraEn, enlace }`. El enlace (`/portal.html#token=…`) se comparte con el cliente.

**Portal (lado cliente, permiso `portal.acceso`)**

| Método | Ruta | Descripción |
|---|---|---|
| `GET` | `/portal/resumen` | Estado de cuenta (facturas con pendiente, totales) + pedidos, presupuestos y albaranes. |
| `GET` | `/portal/catalogo` | Catálogo de artículos con el precio de la tarifa del cliente. |
| `POST` | `/portal/pedidos` | Crea un pedido (borrador) con los artículos elegidos (`{ Lineas:[{ ProductoId, Cantidad }] }`). |
| `GET` | `/portal/pedidos/{id}` | Líneas de un pedido del cliente, para **repetirlo**. |
| `GET` | `/portal/facturas/{id}/pdf` | PDF de una factura del cliente. |
| `GET` | `/portal/pedidos/{id}/pdf` | PDF de un pedido del cliente. |
| `GET` | `/portal/albaranes/{id}/pdf` | PDF de un albarán del cliente. |
| `GET` | `/portal/presupuestos/{id}/pdf` | PDF de un presupuesto que ya se le ha enviado. |

## Self-service: catálogo y pedidos

El portal no es solo consulta: el cliente puede **hacer pedidos** (self-service B2B).

- **Catálogo con su precio**: `/portal/catalogo` lista los artículos activos con el precio que le toca hoy al cliente: el
  de su tarifa (`Cliente.TarifaId`), el de la tarifa por defecto o el de la ficha (ver `tarifas.md`).
  Cada artículo con control de stock trae su **disponibilidad** (existencias del catálogo), que el
  portal muestra como «En stock» / «Sin stock»; los servicios no llevan indicador.
- **En su moneda**: si se le factura en dólares, los precios, el pedido y sus documentos van en dólares al cambio
  del día. Mientras no haya un cambio para ella, en euros. Lo pendiente de cada factura también va en la suya; los totales de la cuenta, en euros.
- **Pedido**: `/portal/pedidos` crea un **Pedido de venta en borrador** a nombre del cliente del token.
  El **precio lo fija el servidor** desde la tarifa del cliente y la cantidad pedida —nunca se confía el precio que mande el
  navegador—, y el pedido entra en el circuito normal de ventas del ERP para que la empresa lo **revise
  y confirme** (confirmar reserva stock; de ahí a albarán y factura). El cliente no factura ni fija
  precios: solo pide.
- **Repetir un pedido**: `/portal/pedidos/{id}` devuelve las líneas de un pedido anterior del cliente;
  el portal las carga en el carrito (saltando lo que ya no esté en el catálogo) para pedir de nuevo con
  un clic, reaplicando el precio actual de la tarifa.
- **Aviso por correo**: al recibir un pedido, el portal avisa por correo a la empresa (al
  `EmailContacto` de la ficha de empresa), con la identidad y firma por empresa del compositor de correo.
  Es **mejor esfuerzo**: el pedido ya está creado y un fallo de correo no lo deshace; sin dirección de
  contacto, no se envía.

## Interfaz

- **ERP**: en *Clientes*, el botón **Portal** emite el acceso y muestra el enlace para copiar y enviar.
- **Cliente**: `portal.html` es una página independiente que, con el token del enlace, muestra un panel
  **Hacer un pedido** (buscador, catálogo con precios, cantidades y carrito con total) y, debajo, el
  estado de cuenta, las facturas (con lo pendiente y vencimientos) y los pedidos/albaranes/presupuestos,
  todos con descarga de PDF.

## Composición

- `IProveedorTokens.GenerarTokenPortal` (Identidad) emite el token acotado.
- `IConsultaDocumentosCliente` (Facturación) lista los documentos del cliente y comprueba pertenencia.
- `GenerarResumenPortal` (Informes) cruza las facturas con lo liquidado en Tesorería
  (`IConsultaTesoreria.LiquidadoPorDocumentosAsync`) para el pendiente; las anuladas/rectificadas no
  cuentan como deuda. Lo que el cliente tiene a favor en una factura lo ve en negativo y como «A su favor».
- Los PDF reutilizan los generadores de Documentos (factura, pedido, albarán, presupuesto).

## Tests

- **Integración (consulta)**: el cliente ve solo sus facturas y su estado de cuenta; descarga el PDF de
  su factura; no puede ver la de otro cliente (404) ni operar el ERP (403); sin token no se entra (401).
- **Integración (self-service)**: el catálogo muestra la **disponibilidad** (stock) de cada artículo;
  el cliente ve el catálogo con su precio; un pedido del portal entra
  como **Pedido de venta en borrador** en el ERP; el pedido vacío se rechaza; el token de portal no
  sirve para operar el ERP (403); el **precio lo pone el servidor**, ignorando el que mande el cliente;
  el detalle de un pedido devuelve sus líneas para **repetirlo** y no deja ver el de otro cliente (404).
- **Unitarios**: composición del **aviso de correo** del pedido (asunto y cuerpo con importe en es-ES).
