# Documentos en el idioma del cliente

El presupuesto, el pedido, el albarán, la factura y los correos con los que se mandan salen en el idioma del cliente: **español** (si no se
dice otro), **inglés, francés, alemán, italiano o portugués**. En pantalla y en lo que se guarda y se declara, todo sigue en español.

## Qué se configura

| Dónde | Qué |
|---|---|
| Ficha del cliente, **Comercial** | «Idioma de los documentos» (`Cliente.Idioma`; código ISO 639-1, vacío = español). También en la importación de clientes, columna *idioma* |
| Ficha del artículo, **Datos** | «Nombre en otro idioma»: uno por idioma (`Producto.NombreEnIdiomas`). También al importar y exportar artículos, con una columna por idioma |
| Forma de pago y concepto adicional por defecto | Lo mismo con su nombre (`FormaPago.NombreEnIdiomas`, `CargoAbonoDefecto.ConceptoEnIdiomas`) |

En la API, `nombreEnIdiomas` es un objeto por código: `{ "en": "Navel orange", "de": "Navelorange" }`. Los vacíos se quitan. Un código que no está da
`idioma.desconocido`; traducir al español, `idioma.espanol_no_se_traduce`.

## Qué cambia en el documento

- **Lo que pone el programa**: títulos, rótulos, columnas, totales, leyendas, avisos («Cancelled»), numeración de páginas. Están en
  `TablasDeTextos`, una fila por texto y una columna por idioma; una prueba comprueba que no falta ninguno.
- **Los artículos**: si la descripción empieza por el nombre del artículo, se cambia por su nombre en ese idioma y se deja lo que vaya detrás:
  «Naranja navel calibre 3» es «Navel orange calibre 3». Lo que se ha escrito a mano, y lo que no tiene nombre en ese idioma, sale como está. Una variante
  sin traducir usa la de su plantilla. Lo mismo con los componentes de un kit que se desglosa.
- **La forma de pago y los cargos**, si tienen nombre en ese idioma. El descuento por pronto pago, el impuesto del plástico y «(por kilo)», siempre.
- **Números y fechas**: «1,234.50» y «03 Dec 2026» en inglés (con solo números, en Estados Unidos sería el 12 de marzo); «1 234,50» en francés; «03.12.2026» en alemán.
- **El país** del domicilio, con su nombre: «Germany», «Allemagne». En los documentos en español, «Alemania» en lugar de «DE».
- **La mención legal** de una operación exenta o con inversión del sujeto pasivo va siempre en español, que es la que vale para la AEAT, y debajo traducida.
  Si la empresa ha escrito la suya, sale solo la suya. «QR tributario» y «VERI\*FACTU» tampoco se traducen: son los textos que manda la orden.
- **Para pagar desde fuera**: si el cliente es de otro país o paga en otra moneda, debajo del IBAN van el banco y su **BIC**, de la cuenta de la empresa o del maestro de entidades bancarias.
- **El nombre del fichero**: `delivery-note-31.pdf`.
- **El correo**: el asunto y el texto, en el del documento. La firma, la que haya puesto la empresa.

## En qué idioma va cada uno

- **Presupuesto, pedido y albarán**: en el del cliente que los **recibe**, el que tenga al imprimirlos.
- **Factura**: en el del cliente que la **paga**, el que tenga al emitirla. Se queda con el idioma y con los nombres que llevaba
  (`Factura.Idioma`, `Factura.Glosario`): una copia dice lo mismo aunque después cambien el catálogo o la ficha. La **rectificativa**, en el que tenga el cliente entonces.
- **Una copia en español** para la empresa: botón «Imprimir en español» de cada ficha, o `?idioma=es`. Con `?idioma=` se saca en cualquiera de los seis:
  - `GET /presupuestos/{id}/pdf`, `GET /pedidos-venta/{id}/pdf`, `GET /albaranes-venta/{id}/pdf`, `GET /facturas/{id}/pdf`
- **Albarán de compra**: documento interno, en español (`GET /compras/albaranes/{id}/pdf`, también con `?idioma=`).
- **Pedido de compra**: en el del **proveedor**, el que tenga al imprimirlo (`GET /compras/pedidos/{id}/pdf`, también con `?idioma=`).
- Al imprimir varios albaranes o facturas de una vez, cada uno va en el suyo.
- En el **portal**, el cliente descarga los suyos en su idioma.

## Qué sigue en español

El ticket, la carta de porte y el DeCA, las listas de precios y el catálogo, los listados y las pantallas del portal. Las observaciones y lo que escribe la empresa salen como estén escritos.

Migraciones: `IdiomaDelCliente` (Terceros), `NombreDelArticuloEnIdiomas` (Catálogo), `FormaPagoEnIdiomas` (Organización) e `IdiomaDeLosDocumentos` (Facturación).
