# Modelos 111, 115 y 190 — Retenciones de IRPF

Dentro del módulo **Informes**. Calculan las retenciones de IRPF que la empresa ha **practicado** a
sus perceptores (profesionales, agricultores, arrendadores…) y generan los modelos **111**
(autoliquidación trimestral), **115** (retenciones de alquileres, trimestral) y **190** (resumen
anual), este último con **fichero telemático** en el diseño de la AEAT.

## Origen de los datos

Las retenciones practicadas se toman de los **gastos registrados con retención**
(`Gasto.RetencionIrpf > 0`, `EstadosGasto.Computa`): cuando la empresa recibe una factura con
retención de IRPF, es la empresa quien retiene ese importe y lo ingresa en Hacienda.

- El **perceptor** se resuelve por su ficha de proveedor (`ProveedorId`), de donde se obtienen
  **NIF** y **provincia**. Si el proveedor es **texto libre**, se usa el **NIF guardado en el
  gasto** (`ProveedorNif`) y los gastos con el mismo NIF son el mismo perceptor. Sin NIF no se
  puede entrar en el fichero oficial del 190: se lista aparte como aviso.
- Las retenciones de rendimientos del trabajo (nóminas) quedan fuera al no gestionarse aquí.

## Claves de retención

Cada gasto con retención se declara con una **clave** (`Nucleo.Comun.ClaveRetencion`). La del gasto
manda; si no tiene, la de la **ficha del proveedor** (`Proveedor.ClaveRetencion`); si tampoco,
**G01**. La clave decide el modelo:

| Código | Clave · subclave del 190 | Modelo | Uso |
|---|---|---|---|
| `G01` | G · 01 | 111 y 190 | Actividad profesional, tipo general (15 % / 7 %). |
| `G02` | G · 02 | 111 y 190 | Recaudadores municipales, mediadores de seguros, delegados de Loterías. |
| `G03` | G · 03 | 111 y 190 | Art. 101.5.a) LIRPF, segundo párrafo. |
| `H01` | H · 01 | 111 y 190 | Actividad empresarial en estimación objetiva (1 %). |
| `H02` | H · 02 | 111 y 190 | Actividad agrícola o ganadera (2 %). |
| `H03` | H · 03 | 111 y 190 | Engorde de porcino y avicultura (1 %). |
| `H04` | H · 04 | 111 y 190 | Actividad forestal (2 %). |
| `ARR` | — | 115 | Arrendamiento de inmueble urbano (19 %). |

Un mismo perceptor con dos claves sale en dos registros del 190 y cuenta **una vez** en el nº de
perceptores del 111. `GET /impuestos/claves-retencion` (autenticado) devuelve el catálogo
(`codigo`, `clave`, `subclave`, `modelo`, `nombre`) para los desplegables.

## Modelo 111 (trimestral)

Resumen del trimestre: número de perceptores, base de las percepciones, retenciones e importe a
ingresar. Es una **ayuda**: el 111 se presenta por formulario en la Sede de la AEAT.

`GET /informes/modelo-111?anio={a}&trimestre={1-4}` · permiso `informe.leer`.
`GET /informes/modelo-111/csv?anio={a}&trimestre={1-4}` · permiso `datos.exportar` → casillas en CSV.

## Modelo 115 (trimestral)

Retenciones practicadas a los **arrendadores** (gastos con clave `ARR`): nº de arrendadores, base,
retenciones, importe a ingresar y la lista de arrendadores (para preparar el resumen anual, el
modelo 180, que además pide los datos del inmueble y aún no se genera).

`GET /informes/modelo-115?anio={a}&trimestre={1-4}` · permiso `informe.leer`.
`GET /informes/modelo-115/csv?anio={a}&trimestre={1-4}` · permiso `datos.exportar` → casillas en CSV.

## Modelo 190 (anual) y fichero oficial

Detalle por perceptor de las percepciones y retenciones del ejercicio (la suma de los cuatro 111).

- `GET /informes/modelo-190?anio={a}` · permiso `informe.leer` → resumen JSON (perceptores + los que
  no tienen NIF).
- `GET /informes/modelo-190/fichero?anio={a}` · permiso `datos.exportar` → **fichero telemático**
  (`text/plain`).

### Fichero telemático (diseño de registro AEAT)

Implementado en `AeatFicheros.cs` (constructor de registros de ancho fijo) y `FicheroModelo190.cs`.
Convenciones **oficiales** aplicadas:

- Registros de **500 posiciones**, codificación **ISO-8859-1**, separados por CRLF.
- Un registro **tipo 1** (declarante) seguido de un registro **tipo 2** por perceptor.
- **Numéricos**: a la derecha, ceros a la izquierda, 2 decimales implícitos (sin coma); el **signo**
  va en un campo aparte («N» negativo, espacio positivo).
- **Alfanuméricos**: a la izquierda, blancos a la derecha, MAYÚSCULAS sin acentos (la **Ñ** se
  conserva). Provincia por **código INE** (mapeada desde el nombre; «99» si se desconoce).

> **Validación (importante):** en el entorno de construcción no fue posible descargar los PDF
> oficiales del diseño de registro de la AEAT para confirmar cada offset byte a byte, por lo que
> algunos rellenos del bloque de totales del tipo 1 siguen el diseño estándar publicado. Como hace
> cualquier software fiscal, **el fichero generado debe validarse con el servicio de predeclaración /
> validación de la AEAT** antes de su presentación oficial. Las posiciones están centralizadas como
> constantes en `FicheroModelo190.cs` para ajustarlas con facilidad.

## Tests

- **Unitarios** (`RetencionesIrpfTests`): cálculo del 111 (suma por trimestre, recuento de
  perceptores), del 190 (agregación por perceptor, separación de los que no tienen NIF), y del
  **fichero** (registros de 500, cabecera `1190`, perceptor `2190`, NIF/clave/subclave/provincia y
  campos de importe en sus posiciones, mayúsculas sin acentos con Ñ, codificación del signo, códigos
  de provincia). Claves: el alquiler va al 115 y no al 111/190; sin clave en el gasto manda la ficha;
  un perceptor con G01 y H02 da dos registros y cuenta una vez; el texto libre usa el NIF del gasto.
  `ClaveRetencionTests` (Terceros): catálogo, clave/subclave, normalización y ficha del proveedor.
- **Integración** (`RetencionesIrpfEndpointsTests`, `FacturaProveedorEnGastoTests`): alta de
  proveedor + gasto con retención → modelo 111 y 190 correctos y descarga del fichero (líneas de
  500); aviso cuando no hay perceptores con NIF; arrendador (clave de la ficha) en el 115 y agricultor
  H02 en el 111 y en el fichero del 190 con «H02»; catálogo de claves; clave inválida → 400.

## Interfaz

En **Informes**, panel «Retenciones de IRPF» con el 111 y el 115 del trimestre elegido, el detalle
del 190 (con la clave y subclave de cada perceptor) y los botones **↓ CSV 111**, **↓ CSV 115** y
**↓ Fichero oficial 190**, con el aviso de validar en la AEAT. La clave se elige en la ficha del
proveedor (pestaña fiscal) y se puede cambiar en cada gasto.
