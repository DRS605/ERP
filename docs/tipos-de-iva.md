# Tipos de IVA configurables por empresa

Cada empresa gestiona su propio **catálogo de tipos de IVA** desde una pantalla propia
(**Ajustes → Tipos de IVA**). El catálogo cubre todas las casuísticas habituales de la
facturación española: tipos ordinarios (21/10/4 %), operaciones **exentas**, **no sujetas**,
con **inversión del sujeto pasivo (ISP)**, de **importación** y **intracomunitarias**.

## Modelo

- `TipoIva` (`catalogo.tipo_iva`) es un **maestro por empresa**: filtro y **RLS por empresa**
  (`app.empresa_actual`). El código es único dentro de la empresa (índice único
  `(empresa_id, codigo)`).
- Campos: `Codigo` (estable, en mayúsculas — p. ej. `IVA21`, `ISP`, `EXENTO`), `Nombre`,
  `Porcentaje`, `RecargoEquivalencia`, `Clase`, `MencionFactura` (mención legal a imprimir) y
  `Activo`.
- La **clase** (`ClaseIva`) determina el comportamiento fiscal:

  | Clase | Repercute IVA | Uso típico |
  |---|---|---|
  | `Ordinario` | Sí | 21 %, 10 %, 4 % |
  | `Exento` | No | Operación exenta (art. 20 LIVA, etc.) |
  | `NoSujeto` | No | Operación no sujeta a IVA (art. 7) |
  | `InversionSujetoPasivo` | No | ISP (art. 84.Uno.2º LIVA) |
  | `Importacion` | Sí | IVA de la importación |
  | `Intracomunitario` | No | Entregas/adquisiciones intracomunitarias (art. 25) |
  | `Exportacion` | No | Exportación de bienes fuera de la UE (art. 21) |
  | `Viajeros` | No | Régimen especial de viajeros (art. 21.2º) |
  | `BienesUsados` | No | REBU — bienes usados/arte/antigüedades (art. 135) |
  | `AgenciasViajes` | No | Régimen especial de agencias de viajes (art. 141) |
  | `OroInversion` | No | Oro de inversión exento (art. 140 bis) |
  | `CriterioCaja` | Sí | RECC — devengo al cobro (art. 163 decies) |
  | `AgriculturaCompensacion` | Sí* | REAGP — compensación a tanto alzado (art. 130) |
  | `VentanillaUnicaOSS` | Sí | OSS — IVA del país de destino en ventas B2C UE (art. 163 unvicies) |
  | `Igic` | Sí | Impuesto General Indirecto Canario |

  \* En el REAGP no se repercute IVA en sentido estricto: se añade una **compensación a tanto
  alzado** (12 % agrícola/forestal, 10,5 % ganadera/pesquera) que el modelo trata como porcentaje
  repercutido por producir el mismo efecto sobre el importe.

### Regímenes especiales (alcance actual)

Los regímenes especiales están modelados como **clases con su mención legal**, de forma que la
factura ya sale correcta a efectos de repercusión y menciones. Su **mecánica completa** llega con
el bloque fiscal:

- **Viajeros**: se modela la exención y la mención; el documento **DIVA**, la validación de viajero
  **no residente en la UE** y la **devolución** del IVA se implementarán después.
- **Bienes usados (REBU)** y **agencias de viajes**: se modelan como operación sin cuota desglosada
  con su mención; el **cálculo sobre el margen** llega con el bloque fiscal.
- **Criterio de caja (RECC)**: repercute IVA al tipo ordinario con su mención; el **diferimiento del
  devengo al cobro** (libros y modelo 303) se tratará en el bloque fiscal.
- **Agricultura, ganadería y pesca (REAGP)**: la **compensación a tanto alzado** (12 % / 10,5 %) se
  añade al importe y se estampa la mención. Desde T7d3b, en las compras al agricultor va a la casilla 42
  del 303, a las 60 y 61 del 390, a su columna del libro de recibidas y al SII como F6 con clave 02
  (ver [gastos](modulos/gastos.md)).
- **Ventanilla única (OSS)**: repercute el **IVA del país de destino** con su mención; el modelo 369
  y la selección automática del tipo por país llegan con el bloque fiscal.

### IGIC (Canarias)

Una empresa con operaciones en Canarias añade los tipos del IGIC desde Tipos de IVA (`POST /tipos-iva/canarias`): 7 %
general, 3 %, 5 %, 1 %, 0 %, 9,5 %, 15 % y 20 %. Solo entran los que falten y son editables, como los demás.

> Los porcentajes salen de fuentes secundarias (la web del Gobierno de Canarias no se pudo consultar al hacerlo). Antes de
> facturar con ellos conviene que los confirme la asesoría.

- Sus códigos **empiezan por IGIC** y ese prefijo está reservado a la clase (`tipoiva.igic_codigo`, `tipoiva.igic_clase`): el
  código guardado en la línea basta para saber qué impuesto lleva un documento, aunque el tipo cambie o se desactive.
- Facturas, presupuestos, pedidos y sus PDF dicen «IGIC» (o «Impuestos» si una factura lleva los dos, con su cuadro separado).
- No entra en el 303, el 390, los libros de IVA ni el SII de la AEAT. Tiene su libro y su liquidación trimestral (modelo 420)
  y anual (425): ver [informes](modulos/informes.md#igic-canarias).
- En el registro VeriFactu y en Facturae va con el código de impuesto 03.
- Para que sea el impuesto que se propone, se fija «IVA por defecto» en los ajustes de ventas.

Sin hacer: el AIEM, la presentación telemática de los modelos canarios y el SII de la Agencia Tributaria Canaria.

### Regímenes del contribuyente (no son clases de línea)

Algunos "regímenes" del IVA **no se modelan como tipo de línea** porque no cambian el cálculo de
una operación concreta, sino el régimen del sujeto pasivo. Se documentan aquí para dejar claro por
qué no aparecen en el catálogo de tipos:

- **Régimen simplificado (módulos)**: el sujeto repercute IVA ordinario en sus ventas; la
  especialidad está en el cálculo de su liquidación (modelo 303 simplificado), no en la factura.
- **Recargo de equivalencia**: se aplica como **campo aparte** en cada tipo (`RecargoEquivalencia`)
  y en la emisión (bandera `RecargoEquivalencia`), no como una clase.
- **Grupo de entidades** y **régimen de depósito distinto del aduanero**: afectan a la
  consolidación/liquidación, no a la línea de factura.

Cuando llegue el bloque fiscal, estos regímenes se reflejarán como **parámetros de empresa** que
condicionan los modelos, no como tipos de IVA.

- **Invariante**: una clase que no repercute (`Exento`, `NoSujeto`, `InversionSujetoPasivo`,
  `Intracomunitario`) **no admite porcentaje > 0**; su `PorcentajeRepercutido` es siempre 0.
  `Ordinario` e `Importacion` sí repercuten el porcentaje configurado.

## Siembra automática

La primera consulta del catálogo de una empresa (`GET /tipos-iva`) **siembra** el conjunto
predeterminado si está vacío: `IVA21`, `IVA10`, `IVA4`, `IVA0` (Exento), `NOSUJETO`, `ISP`,
`INTRA`, `IMPORT21` y los regímenes especiales `EXPORT`, `VIAJEROS`, `REBU`, `AGENCIAS`, `ORO`,
`CAJA21`, `REAGP12` y `REAGP105`. A partir de ahí la empresa puede editar, desactivar o añadir tipos
propios (por ejemplo un tipo `OSS` de clase `VentanillaUnicaOSS` con el porcentaje del país de
destino). No se duplica en consultas posteriores.

Mientras una empresa **no tiene ningún tipo** (nadie ha abierto aún Tipos de IVA), quien resuelve un
código (`ITiposIvaRepositorio.ResolverAsync`, y con él la ficha de proveedor, los gastos y las
facturas) lo busca en ese conjunto predeterminado. Así `NOSUJETO`, `REAGP12` o `IVA10` se aceptan
desde el primer día, por ejemplo al importar proveedores o al proponer el IVA de un acreedor de la
Administración. Un código que no está en el conjunto sigue dando su error (`proveedor.iva_desconocido`).
En cuanto la empresa tiene algún tipo, solo cuenta su catálogo.

## API

- `GET /tipos-iva` — lista (y siembra si procede). Requiere autenticación.
- `POST /tipos-iva` — alta de un tipo. Requiere permiso `empresa.ajustes`.
- `PUT /tipos-iva/{id}` — edición. Requiere permiso `empresa.ajustes`.

El `Clase` se acepta como cadena (`"Exento"`, `"InversionSujetoPasivo"`, …). Un código
duplicado devuelve `409`; una clase sin repercusión con porcentaje devuelve `400`.

## Pantallas

Las dos UI, la clásica (`CLASES_IVA`) y la React (`TiposIva.tsx`), ofrecen las **14 clases** y siguen
la misma regla que el servidor:

- **Porcentaje y recargo**: solo en las clases que repercuten (Ordinario, Importación, Criterio de caja,
  REAGP y OSS).
- **Mención legal**: en todas salvo Ordinario e Importación.

Al editar se conserva la mención aunque el campo no se muestre. Si llega una clase que la pantalla no
conoce, se muestra tal cual y se guarda con su porcentaje, y decide el servidor. No se pone a 0.

## Efecto en la emisión

Al emitir una **factura**, un **ticket** (factura simplificada) o una **rectificativa**, la
resolución de líneas consulta primero el catálogo de la empresa por el código de IVA de la
línea:

1. Si el código existe en el catálogo de la empresa, se usa su `PorcentajeRepercutido`
   (**0** en las clases sin repercusión → **cuota 0**, base íntegra) y, si procede, su recargo
   de equivalencia.
2. Si no está configurado, se recurre al **catálogo estatal** estático (compatibilidad hacia
   atrás: una empresa sin catálogo propio sigue facturando con los tipos fijos).

## Efecto en el resto de módulos (gastos, recepción, recurrentes, contabilización)

Los módulos distintos de la factura de venta aplican **el mismo criterio** a través del puerto
básico `IResolverIvaBasico` (Núcleo) y del ayudante `ResolucionIva`: resuelven el código de IVA
contra el **catálogo editable de la empresa** y, si no existe, contra el **catálogo estatal**.
Así, si una empresa edita el porcentaje de un tipo (p. ej. IVA21 → 20 %), el **gasto**, la
**factura recibida**, la **factura recurrente** y el **asiento de compra** usan exactamente el
mismo porcentaje que la factura de venta, sin divergencias entre módulos. Este puerto expone solo
el número (código + porcentaje + recargo), no las casuísticas de repercusión/mención propias de
la emisión.

Además, las **menciones legales** de los tipos usados (exención, ISP, no sujeto,
intracomunitario…) se reúnen y se **estampan en la factura** (`MencionFiscal`), se muestran en
el detalle del SPA y se imprimen en el **PDF** (A4 y ticket 80 mm), cumpliendo la obligación de
indicar la mención correspondiente cuando la operación no repercute IVA.

## Nota sobre VeriFactu / modelos fiscales

La **propagación completa** de estas clases a las casillas de los modelos 303/390 y a las
categorías fiscales de Facturae/VeriFactu se activará junto con la puesta en marcha fiscal
(VeriFactu). El catálogo, la pantalla y el cálculo de la cuota (cuota 0 en exención/ISP/no
sujeto/intracomunitario) ya están operativos y son la base sobre la que se conectará esa
propagación sin rehacer el modelo.
