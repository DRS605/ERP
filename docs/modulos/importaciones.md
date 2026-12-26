# Importaciones: declaraciones aduaneras (DUA)

Una factura de un proveedor de fuera de la Unión no lleva IVA: el IVA lo liquida la aduana. El documento que permite deducirlo es la declaración de importación (art. 97 LIVA), y con ella se declara en el modelo 303, en el libro de
facturas recibidas y en el SII. La declaración se registra como un documento más del registro de facturas de compra (misma serie, **FC**, mismo contador), con sus datos aduaneros en `gastos.gasto.dua` (jsonb).

Código: `Gastos/Dominio/Dua.cs`, `Gastos/Aplicacion/PreparacionDua.cs` y `ConsultaDuas.cs`, `Compras/Aplicacion/PropuestaDeDua.cs`, `Informes/Aplicacion/ImportacionesEnLibros.cs` y `Api/Endpoints/EndpointsImportaciones.cs`.
Pantallas: `pages/Importaciones.tsx`, `NuevoDua.tsx` y `FichaDua.tsx`, con `components/DatosDua.tsx` y `lib/importaciones.ts`.

## La factura del proveedor extranjero

Es de importación (`importacion`) la factura de un proveedor con régimen de IVA «Importación» que trae mercancía sin IVA. Mientras no está en una declaración aparece en **Compras › Importaciones › Facturas pendientes de DUA**, en el filtro
«Pendientes de DUA» de las facturas de compra y en los pendientes del cierre de periodo. Sus servicios (una puesta en marcha, una licencia) van con inversión del sujeto pasivo y no esperan ninguna declaración.

Al actualizar desde una versión anterior se marcan solo las facturas del año en curso.

## La declaración

| Dato | Regla |
|---|---|
| Tipo de documento | Declaración de importación, liquidación complementaria o rectificación de la declaración. No cambia una vez registrada. |
| Nº de referencia (MRN) | 18 caracteres (`26ES00461110000012`); se guarda en mayúsculas, sin espacios ni guiones. El de una liquidación complementaria empieza por `LC`, `QZC`, `QRC`, `QCL`, `Q7C`, `A01` o `A02`. Un número repetido se rechaza (409). |
| Fecha de admisión y de registro | La de admisión es la del documento; la de registro, la del periodo en que se deduce. |
| Aduana | Oficina, hasta 120 caracteres. Se propone la de la última. |
| Pago a la aduana | **Representante aduanero**, que lo adelanta y lo repercute en su factura, o **directo a la aduana**. |
| Ingreso del IVA | En la aduana, o **diferido al modelo 303** (art. 74.1 RIVA). |
| Facturas importadas | Las de importación del mismo registro, hasta 200. Cada una, en una sola declaración vigente. |
| Valor en aduana | El de las facturas, en euros; se corrige si la declaración añade fletes o seguros. |
| Aranceles y gravámenes | Uno por código (A00 derechos, A30 antidumping…), con su cuenta (600 por defecto: forman parte del precio de adquisición). |
| IVA a la importación | Base y cuota por tipo. La base propuesta es la de los artículos de cada tipo más los aranceles en proporción. La cuota admite hasta 1 € de diferencia con la calculada, para dejar la de la declaración. Se puede indicar la parte deducible. |

**Coste de la mercancía.** Los aranceles y el IVA no deducible se imputan al coste de entrada de los albaranes de esas facturas (por importe, kilos, unidades o bultos), igual que la factura de un transportista.

**Situación.** Pendiente de aprobación, pendiente de liquidar (falta la factura del representante), liquidado, pendiente de pago, pagado, a favor, sin importe a pagar o anulado.

## La factura del representante

Al facturarle al representante, «Recuperar pendiente» y la propia factura nueva traen sus declaraciones sin liquidar como **suplido** («Liquidación de aduana»), por el total que adelantó; él añade sus honorarios con su IVA. Desde ese momento la
declaración queda liquidada: no cambia de importe ni de representante, ni se anula mientras esa factura esté vigente (sus notas sí se corrigen). También figuran en «Conceptos por acreedor».

## Asientos

| | Debe | Haber |
|---|---|---|
| DUA adelantado por el representante | 600 aranceles · 472 IVA | 555 |
| Factura del representante | 555 suplido · 624 honorarios · 472 | 400/410 representante |
| DUA pagado a la aduana | 600 aranceles · 472 IVA | 4756 H.P. acreedora por importaciones |
| IVA diferido | 472 | 477 |

La que se paga a la aduana tiene su vencimiento y se paga como cualquier factura de compra; con el IVA diferido solo se deben los aranceles.

## Impuestos

- **303**: casillas 32 y 33 (importaciones de bienes corrientes) y, si es diferido, la **77**, que se suma al resultado. **390**: IVA deducible en importaciones.
- **Rectificaciones** (40 y 41): la rectificación de una declaración lleva solo la diferencia, con signo, en el periodo en que se registra. Lleva el mismo MRN y otra fecha de admisión.
- **Libro de facturas recibidas**: el asiento es el de la declaración («DUA», «DUA rectificado», «Liquidación complementaria»), con su MRN.
- **SII** (criterio de las preguntas frecuentes de la AEAT, 4.5): tipo **F5**, con el MRN como número, la empresa como emisor y la fecha de admisión; las liquidaciones complementarias, **LC**. La factura extranjera no se envía si su declaración se ha
  registrado en el mismo mes o antes; si llega antes, se envía como **F6** con clave **13** y sin cuota. La del representante se envía solo por sus honorarios.
- **347**: ni la factura extranjera ni la declaración.

## Transporte y origen

El contenedor, el conocimiento de embarque, los lugares de carga y descarga, el país de expedición y el origen de cada mercancía se anotan en el [albarán de compra](compras.md) con el que entra.

## API

Lectura con `gasto.leer`; escritura con `gasto.gestionar`.

| Método y ruta | |
|---|---|
| `GET /compras/importaciones?desde&hasta&proveedorId&situacion&texto` | `{declaraciones, hayMas}` |
| `GET /compras/importaciones/nueva?factura=…&factura=…` | Facturas pendientes, valor en aduana, bases por tipo, albaranes, y el representante, la aduana y la forma de pago de la última |
| `GET /compras/facturas?sinDua=true` | Facturas pendientes de declaración |
| `POST /compras/facturas/calcular` | Vista previa, con todas las validaciones |
| `POST /compras/facturas` · `PUT /compras/facturas/{id}` | Con `dua: {clase, pago, diferido, aduana, valorEnAduana, facturas[], impuestos[{codigoIva, base, cuota, recargo, porcentajeDeducible}], anteriorId \| anteriorNumero, anteriorFecha}`. `proveedorId` es el representante, `numeroFacturaProveedor` el MRN, `fechaFactura` la admisión y `lineas` los aranceles |
| `POST /compras/facturas/{id}/anular`, `/adjuntos`; `GET …/pagos`, `…/asiento` | Los de cualquier factura de compra |

`GET /compras/facturas/{id}` devuelve además `declaraciones` (de una factura extranjera, sus DUA; de un DUA, los que lo rectifican o complementan) y `liquidaciones` (las facturas del representante).

Errores: `gasto.dua_numero`, `.dua_no_valido`, `.dua_sin_anterior`, `.dua_sin_impuestos`, `.dua_sin_representante`, `.dua_impuesto`, `.dua_linea` (400), `.dua_factura_desconocida`, `.dua_anterior_desconocido` (404), `.dua_factura_no_vale`,
`.dua_liquidado`, `.factura_duplicada` (409).

## Pruebas

`DuaTests` (dominio), `SiiRecibidasTests` y `ImpresoCargosAcreedorTests` (informes), `ImportacionesCompraEndpointsTests` (circuito completo: coste, asientos, 303, libro, SII, 347, liquidación, rectificación, aprobación) y, en la interfaz,
`lib/importaciones.test.ts` y `pages/importaciones.test.tsx`.
