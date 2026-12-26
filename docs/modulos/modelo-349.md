# Modelo 349 — Operaciones intracomunitarias

Dentro del módulo **Informes**. Declaración recapitulativa de las operaciones intracomunitarias del
periodo, con **fichero telemático** en el diseño de registro de la AEAT.

## Marca de operación intracomunitaria

Un cliente o proveedor es **operador intracomunitario** cuando su **NIF-IVA (VIES)** es de **otro
Estado miembro**:

- el país sale del prefijo del NIF-IVA (`DE123456789`) o, si se escribió sin prefijo, del país de
  la ficha;
- Grecia se declara como `EL`, como en el VIES;
- un NIF-IVA español (`ESB…`) o de fuera de la UE no es intracomunitario.

`IdentificadorAeat.OperadorIntracomunitario` normaliza el NIF-IVA (sin espacios, guiones ni puntos).

- **Entregas (clave E)**: facturas emitidas cuyo cliente es operador intracomunitario. La ficha se
  busca por id y, si no, por el NIF fiscal congelado en la factura.
- **Adquisiciones de bienes (clave A) y de servicios (clave I)**: facturas de compra cuyo proveedor (por id) es operador intracomunitario. Si cada línea es mercancía o
  servicio lo dice el tipo de su artículo; sin artículo, en una factura sin mercancía es un servicio si va a una cuenta de servicios exteriores (62) o si el proveedor es un
  acreedor. Los portes y demás gastos que el proveedor cobra con su mercancía son parte de la base de ella (LIVA, arts. 78 y 82). La clave se ve en la línea y se cambia en su
  contabilización (`servicio`). Una rectificativa lleva la de la línea que corrige. Lo registrado antes de esta versión sigue en la clave A, con la que se declaró, hasta que se
  corrija la factura.
- Se agrupa por clave y NIF-IVA y se suma la **base imponible** del trimestre. Una entrega va en el trimestre en que se devenga: el día de la
  factura o, si se hace más tarde, el 15 del mes siguiente al del envío (ver [Informes](informes.md#a-qué-periodo-va-cada-venta-v1b2)).
- **Rectificaciones**: una rectificativa de una factura que se declaró en otro trimestre no resta en este. Va aparte, diciendo qué ejercicio y periodo corrige, cuánto es
  ahora **todo** lo de ese operador en aquel periodo (`BaseRectificada`) y cuánto se había declarado (`BaseAnterior`), contando lo que ya se hubiera corregido antes. Si es del
  mismo trimestre, simplemente se declara lo que queda. La que corrige facturas de varios trimestres, un rápel, corrige cada uno en lo suyo.
- Un operador con **base negativa** en el trimestre por abonos sueltos, que no dicen qué factura corrigen, no entra en el fichero. Se devuelve en `Negativos` y la
  pantalla lo avisa: hay que hacer la rectificativa de la factura que toque.

## API

- `GET /informes/modelo-349?anio={a}&trimestre={1-4}` · `informe.leer` → resumen JSON
  (`Operadores`, `Rectificaciones` y `Negativos`).
- `GET /informes/modelo-349/fichero?anio={a}&trimestre={1-4}` · `datos.exportar` → **fichero
  telemático** (`text/plain`). Admite `justificante`, `sustituye` y `contacto`, igual que el 347.
  El justificante por defecto es `349` + ejercicio + trimestre (2 cifras) + `0001`.

## Fichero telemático (diseño de registro AEAT, Orden HAC/174/2020 y siguientes)

`FicheroModelo349.cs` sobre `RegistroAeat`.

| Registro | Posiciones | Contenido |
| --- | --- | --- |
| Tipo 1 | 1-58 | `1`, `349`, ejercicio, NIF, razón social, soporte `T` |
| | 59-135 | Teléfono, persona de contacto, nº de justificante, sustitutiva y nº sustituido |
| | 136-137 | Periodo (`1T`–`4T`) |
| | 138-161 | Nº de operadores e importe total (13+2, sin signo) |
| | 162-185 | Nº de rectificaciones e importe total de sus bases rectificadas (13+2) |
| Tipo 2 | 18-75 | En blanco |
| | 76-92 | NIF-IVA del operador: país (2) + número |
| | 93-132 | Nombre o razón social |
| | 133 | Clave (E/A/I) |
| | 134-146 | Base imponible (11+2, sin signo). En una rectificación, en blanco |
| | 147-152 | Solo en una rectificación: ejercicio y periodo que corrige (`20261T`) |
| | 153-165 | Base rectificada: todo lo del operador en aquel periodo, ya corregido (11+2) |
| | 166-178 | Base que se había declarado (11+2) |

La clave (133) y la base (134-146) están contrastadas con el diseño publicado. **Valida el fichero
con el servicio de predeclaración de la AEAT** antes de presentarlo.

## Alcance (honesto)

Se cubren las claves **E** (entregas de bienes), **A** (adquisiciones de bienes) e **I** (adquisiciones de servicios).
Los servicios prestados (S), las triangulares (T) y las ventas en consigna (R/D/C) no se derivan automáticamente
y quedan para el módulo de Impuestos.

## Tests

- **Unitarios**:
  - `Modelo349Tests`: entregas y adquisiciones, filtro por trimestre, el fichero posición a posición,
    las claves A e I de una misma factura y de su rectificativa, NIF-IVA español excluido, país de la ficha sin prefijo, Grecia como EL, los registros de rectificación
    y los abonos sueltos fuera del fichero.
  - `AeatPresentacionTests`: casos del NIF-IVA.
- **Integración** (`FacturaCompraLineasEndpointsTests`: mercancía, portes y servicios de un mismo proveedor, su corrección y su rectificativa;
  `FicherosAeatInformativasTests`, `InformesEndpointsTests`): cliente francés con
  NIF-IVA sin prefijo frente a un cliente con NIF-IVA español; el fichero en sus posiciones; un
  justificante de otro modelo da 400.

## Interfaz

En Terceros, campo **NIF-IVA intracomunitario** en las fichas de cliente y proveedor. En Informes
(clásica y React), panel «Modelo 349» con los operadores del trimestre, lo que corrige de otros, el aviso de los abonos sueltos
y el botón **↓ Fichero oficial 349**, que pide el nº de justificante, la declaración que se
sustituye y la persona de contacto.
