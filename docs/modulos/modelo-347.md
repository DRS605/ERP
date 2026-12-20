# Modelo 347 — Operaciones con terceros

Dentro del módulo **Informes** (junto al 390, en la «declaración anual»). Lista los clientes y
proveedores con los que las operaciones del año superan **3.005,06 €** (IVA incluido) y genera el
**fichero telemático** con el diseño de registro de la AEAT (Orden EHA/3012/2008 y sus
modificaciones, hasta la Orden HAC/1431/2025).

## Cálculo

- **Clientes, clave B** (ventas del declarante): facturas emitidas del ejercicio, agrupadas por NIF
  (o por nombre si no hay NIF). El domicilio y el NIF-IVA salen de la ficha del cliente, buscada por
  id y, si no, por NIF.
- **Proveedores, clave A** (compras): gastos que computan (no anulados ni pendientes de aprobar),
  agrupados por proveedor. Un gasto sin proveedor dado de alta se agrupa por el NIF guardado en el
  gasto y, si no lo tiene, por el texto libre.
- **Importe**: el total de cada factura, es decir base, IVA y recargo de equivalencia, con su
  desglose por trimestre (T1–T4).
- **Exclusiones** (art. 33.2 del RD 1065/2007: operaciones que se declaran en otro modelo):
  - documentos con **retención de IRPF**, emitidos o recibidos, porque van al 190 o al 180;
  - documentos con terceros de **fuera de España**: si tienen NIF-IVA de otro Estado miembro van
    al 349; si no, son exportaciones o importaciones.
  - facturas de clientes y gastos de proveedores marcados en su ficha como **«Excluir del modelo
    347»** (pestaña Fiscal), para los casos que la gestoría declara por otra vía.
  El resumen cuenta los documentos excluidos por cada motivo (`DocumentosConRetencion`,
  `DocumentosExtranjero`, `DocumentosExcluidosFicha`) y las dos pantallas lo avisan.
- **Provincia** (`CodigoProvincia`): las dos primeras cifras del código postal de la ficha (01–52)
  y, si no hay código postal válido, el nombre de la provincia. «99» significa que no se ha podido
  resolver: la pantalla lo marca como «Sin provincia» para completarlo antes de presentar.
- Solo se listan los terceros que superan el umbral. Los terceros **sin NIF** aparecen en el
  resumen pero **no entran en el fichero**.

> **Criterio de retenciones.** Se aplica la exclusión de las operaciones sometidas a retención
> también en las ventas (la factura emitida con IRPF la declara el pagador en su 190), que es el
> criterio práctico más extendido. La DGT tiene consultas (V1208-14, V3210-18) sobre profesionales
> que repercuten IVA y soportan retención; si la gestoría sigue otro criterio, hay que hacerlo
> configurable en el módulo de Impuestos.

## API

- `GET /informes/declaracion-anual?anio={a}` · `informe.leer` → resumen JSON (390 + 347 con clave,
  provincia, trimestres y documentos excluidos).
- `GET /informes/modelo-347/fichero?anio={a}` · `datos.exportar` → **fichero telemático**
  (`text/plain`, ISO-8859-1). Parámetros opcionales:
  - `justificante`: nº de 13 cifras que empieza por 347. Por defecto, `347` + ejercicio + `00` +
    `0001`.
  - `sustituye`: nº de la declaración que se sustituye (declaración **sustitutiva**). Sin
    `justificante`, se usa el siguiente a este.
  - `contacto`: persona con quien relacionarse. Por defecto, la razón social.
  Un justificante o un nº sustituido mal formado, o el mismo número en ambos, devuelve 400
  (`aeat.justificante_invalido`, `aeat.sustituye_invalido`, `aeat.justificante_repetido`).
  No se generan complementarias: el fichero sale siempre completo.

## Fichero telemático (diseño de registro AEAT)

`FicheroModelo347.cs` sobre `RegistroAeat` (convenciones comunes: 500 posiciones, ISO-8859-1,
importes con signo aparte «N» y 2 decimales implícitos, numéricos a ceros cuando no aplican,
alfanuméricos en mayúsculas sin acentos).

| Registro | Posiciones | Contenido |
| --- | --- | --- |
| Tipo 1 | 1-17 | `1`, `347`, ejercicio, NIF del declarante (sin prefijo ES) |
| | 18-58 | Razón social, soporte `T` |
| | 59-107 | Teléfono (9 cifras, de la ficha de la empresa; ceros si no hay) y persona de contacto |
| | 108-135 | Nº de justificante, marca de sustitutiva (122) y nº de la declaración sustituida |
| | 136-160 | Nº de declarados y signo + importe total |
| | 161-185 | Inmuebles y arrendamiento de locales (a ceros) |
| Tipo 2 | 18-75 | NIF del declarado, NIF del representante (blanco), nombre |
| | 76-82 | Tipo de hoja `D`, provincia, país (solo no residentes), clave de operación (82) |
| | 83-98 | Signo + importe anual |
| | 99-135 | Seguro, arrendamiento, metálico, inmuebles y ejercicio del metálico (blancos o ceros) |
| | 136-263 | Por trimestre: signo + importe de las operaciones y signo + importe de inmuebles |
| | 264-305 | NIF operador comunitario, criterio de caja, ISP, depósito (blancos), importe de criterio de caja y BDNS (ceros) |

Las posiciones de clave (82), provincia (77-78), país (79-80), totales del tipo 1 y BDNS (300-305)
están contrastadas con el diseño publicado. Antes de presentar, **valida el fichero con el servicio
de predeclaración de la AEAT**.

Pendiente para el módulo de Impuestos: cobros en metálico, arrendamientos de locales, inmuebles,
criterio de caja, inversión del sujeto pasivo, claves C–G, excluir a las empresas en el SII y la
complementaria.

## Tests

- **Unitarios**:
  - `Modelo347FicheroTests`: posición a posición de los tipos 1 y 2, importes negativos con «N»,
    sustitutiva y teléfono.
  - `Modelo347CalculoTests`: exclusiones por retención y por tercero extranjero o intracomunitario,
    importe con recargo, provincia desde la ficha, gasto sin ficha con NIF, NIF normalizado y
    teléfono en el fichero.
  - `AeatPresentacionTests`: justificante, sustitutiva, NIF, NIF-IVA, provincia y teléfono.
- **Integración** (`FicherosAeatInformativasTests`, `InformesEndpointsTests`): ventas nacionales, con
  retención e intracomunitarias, el fichero en sus posiciones, la sustitutiva con contacto y los 400
  por justificante.

## Interfaz

- **Clásica**: panel «Declaración anual» de Informes. Cada tercero muestra su provincia o «Sin
  provincia», «Sin NIF» si le falta, y los cuatro trimestres. Debajo van los avisos de documentos
  excluidos y de datos que faltan. El botón **↓ Fichero oficial 347** abre un diálogo con el nº de
  justificante, la declaración que se sustituye y la persona de contacto.
- **React**: Informes → «Modelo 347». Rejilla con tercero, NIF, clave, provincia, trimestres e
  importe anual, los mismos avisos y el mismo diálogo al descargar el fichero.
