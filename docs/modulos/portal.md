# Portal de cliente (self-service)

Permite que cada cliente consulte y descargue **sus propios documentos** (facturas, pedidos, albaranes
y presupuestos) y vea su **estado de cuenta** (lo facturado y lo pendiente de pago), sin necesidad de
usuario del ERP. No tiene persistencia propia: reutiliza los documentos de Facturación, los PDF de
Documentos y la cartera de Tesorería.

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
| `GET` | `/portal/facturas/{id}/pdf` | PDF de una factura del cliente. |
| `GET` | `/portal/pedidos/{id}/pdf` | PDF de un pedido del cliente. |
| `GET` | `/portal/albaranes/{id}/pdf` | PDF de un albarán del cliente. |
| `GET` | `/portal/presupuestos/{id}/pdf` | PDF de un presupuesto del cliente. |

## Interfaz

- **ERP**: en *Clientes*, el botón **Portal** emite el acceso y muestra el enlace para copiar y enviar.
- **Cliente**: `portal.html` es una página independiente que, con el token del enlace, muestra el
  estado de cuenta, las facturas (con lo pendiente y vencimientos), y los pedidos/albaranes/presupuestos,
  todos con descarga de PDF.

## Composición

- `IProveedorTokens.GenerarTokenPortal` (Identidad) emite el token acotado.
- `IConsultaDocumentosCliente` (Facturación) lista los documentos del cliente y comprueba pertenencia.
- `GenerarResumenPortal` (Informes) cruza las facturas con lo liquidado en Tesorería
  (`IConsultaTesoreria.LiquidadoPorDocumentosAsync`) para el pendiente; las anuladas/rectificadas no
  cuentan como deuda.
- Los PDF reutilizan los generadores de Documentos (factura, pedido, albarán, presupuesto).

## Tests

- **Integración**: el cliente ve solo sus facturas y su estado de cuenta; descarga el PDF de su factura;
  no puede ver la de otro cliente (404) ni operar el ERP (403); sin token no se entra (401).
