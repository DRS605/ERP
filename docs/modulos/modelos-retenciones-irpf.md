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
| `H01` | H · 01 | 111 y 190 | Actividad agrícola o ganadera, salvo porcino y avicultura (2 %). |
| `H02` | H · 02 | 111 y 190 | Engorde de porcino y avicultura (1 %). |
| `H03` | H · 03 | 111 y 190 | Actividad forestal (2 %). |
| `H04` | H · 04 | 111 y 190 | Actividad empresarial en estimación objetiva (1 %, art. 95.6.2º RIRPF). |
| `ARR` | — | 115 | Arrendamiento de inmueble urbano (19 %). |

Las subclaves H son las del diseño de registro del 190 de la AEAT (posiciones 79-80 del registro de
perceptor). Hasta T7d3b el ERP las tenía corridas una posición (H01 era la estimación objetiva y la
actividad agrícola salía como H02), y el fichero del 190 declaraba a los agricultores con la subclave
de otra actividad. La migración `SubclavesHDel190` (Terceros: proveedor y agricultor; Gastos: gasto)
traduce las claves guardadas: H01→H04, H02→H01, H03→H02 y H04→H03. Su `Down` hace la inversa.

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
  (`text/plain`). Admite `justificante` (13 cifras que empiezan por 190; por defecto `190` +
  ejercicio + `000001`), `sustituye` (declaración sustitutiva) y `contacto`, como el 347 y el 349.

### Fichero telemático (diseño de registro AEAT)

Implementado en `AeatFicheros.cs` (constructor de registros de ancho fijo) y `FicheroModelo190.cs`.
Convenciones **oficiales** aplicadas:

- Registros de **500 posiciones**, codificación **ISO-8859-1**, separados por CRLF.
- Un registro **tipo 1** (declarante) seguido de un registro **tipo 2** por perceptor.
- **Numéricos**: a la derecha, ceros a la izquierda, 2 decimales implícitos (sin coma); el **signo**
  va en un campo aparte («N» negativo, espacio positivo).
- **Alfanuméricos**: a la izquierda, blancos a la derecha, MAYÚSCULAS sin acentos (la **Ñ** se
  conserva). Provincia por **código INE** (mapeada desde el nombre; «99» si se desconoce).

Posiciones (contrastadas con el diseño publicado):

- **Tipo 1**:
  - 59-135: teléfono de la ficha de la empresa, persona de contacto, nº de justificante, marca de
    sustitutiva y nº de la declaración sustituida;
  - 136-144: nº de percepciones;
  - 145-160: signo + importe de las percepciones;
  - 161-175: importe de las retenciones, **sin signo**.
- **Tipo 2**:
  - 76-77 provincia, 78 clave, 79-80 subclave;
  - 81-94: signo + percepción dineraria;
  - 95-107: retenciones;
  - 108-121: signo + especie (ceros);
  - 122-147: ingresos a cuenta (ceros);
  - 148-151: ejercicio de devengo (ceros);
  - 152: Ceuta o Melilla (`0`).
  Los datos adicionales de las claves A, B, C y E (153 en adelante) no se generan, porque el sistema
  solo declara retenciones de proveedores (claves G y H).

> **Validación:** como hace cualquier software fiscal, **valida el fichero en el servicio de
> predeclaración de la AEAT** antes de presentarlo. Las posiciones están centralizadas como
> constantes en `FicheroModelo190.cs`.

## Tests

- **Unitarios** (`RetencionesIrpfTests`): cálculo del 111 (suma por trimestre, recuento de
  perceptores), del 190 (agregación por perceptor, separación de los que no tienen NIF), y del
  **fichero** (registros de 500, cabecera `1190`, perceptor `2190`, NIF/clave/subclave/provincia y
  campos de importe en sus posiciones, mayúsculas sin acentos con Ñ, codificación del signo, códigos
  de provincia). Claves: el alquiler va al 115 y no al 111/190; sin clave en el gasto manda la ficha;
  un perceptor con G01 y H01 da dos registros y cuenta una vez; el texto libre usa el NIF del gasto.
  `ClaveRetencionTests` (Terceros): catálogo, clave/subclave, normalización y ficha del proveedor.
- **Integración** (`RetencionesIrpfEndpointsTests`, `FacturaProveedorEnGastoTests`): alta de
  proveedor + gasto con retención → modelo 111 y 190 correctos y descarga del fichero (líneas de
  500); aviso cuando no hay perceptores con NIF; arrendador (clave de la ficha) en el 115 y agricultor
  H01 en el 111 y en el fichero del 190 con «H01»; catálogo de claves; clave inválida → 400.
  `ReagpFiscalEndpointsTests`: un recibo de compensación con retención al 2 % sale en el 111 (base sin
  la compensación) y en el 190 con clave H y subclave 01, y el fichero lleva «H01».

## Interfaz

En **Informes**, panel «Retenciones de IRPF» con el 111 y el 115 del trimestre elegido, el detalle
del 190 (con la clave y subclave de cada perceptor) y los botones **↓ CSV 111**, **↓ CSV 115** y
**↓ Fichero oficial 190**. Este último abre un diálogo con el nº de justificante, la declaración que
se sustituye y la persona de contacto, y recuerda validar el fichero en la AEAT. La clave se elige en la ficha del
proveedor (pestaña fiscal) y se puede cambiar en cada gasto.
