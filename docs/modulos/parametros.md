# Parámetros de la instalación

Sección **Parámetros** (en *Administración*) para los ajustes tipados de la instalación. Core evita la
"bolsa" genérica de miles de parámetros clave/valor (difícil de mantener) a favor de **parámetros
tipados por área**, con su propia pantalla y validación. El primer bloque es la **codificación de
maestros**.

## Codificación de maestros (longitud de código)

Fija la **longitud fija** del código autonumerado de cada maestro. El siguiente código se rellena con
**ceros a la izquierda** hasta esa longitud (`0` = sin relleno, el número tal cual). Afecta solo a los
códigos **nuevos**; los existentes no se tocan.

- **Entidades**: `cliente`, `proveedor`, `agricultor` (sus códigos son únicos **por grupo**).
- **Rango**: 0–12 (12 = tamaño de la columna de código de tercero).
- Ejemplo: con longitud 7, el siguiente código es `0000001`, luego `0000002`…

### Diseño

- Agregado **`ParametroCodificacion`** (`AlxorCore.Organizacion`), por grupo, único `(grupo, entidad)`.
  Guarda la `Longitud` y sabe `Formatear(numero)` (relleno con ceros; si el número ya es más largo, no
  se trunca).
- Puerto **`IFormatoCodigos`** (`AlxorCore.Nucleo.Aplicacion`): lo publica Organización (adaptador
  `AdaptadorFormatoCodigos`) y lo consume **Terceros** en `SiguienteCodigoAsync` de cliente, proveedor y
  agricultor. Sin parámetro, devuelve el número sin relleno (compatibilidad hacia atrás).
- El código autonumerado se guarda con **`EstablecerCodigoExacto`**, que conserva el relleno. El
  `EstablecerCodigo` normal (entrada manual) sigue **normalizando** (solo dígitos, sin ceros a la
  izquierda) para deduplicar lo que teclea el usuario; por eso se separan los dos caminos.
- API: `GET /parametros/codificacion` (longitud por entidad, siempre las tres) y
  `PUT /parametros/codificacion` (lista `{entidad, longitud}`). Permiso: *ajustes de empresa*.
- UI: *Administración → Parámetros*, con un campo de longitud por maestro y una vista previa en vivo
  («Ejemplo: 7 → 0000007»).

### Tests

- Sin parámetro, el código no lleva relleno (`1`).
- Con longitud 7, cliente nuevo → `0000001`, y el siguiente → `0000002`.
- La longitud es independiente por maestro (cliente 4, proveedor 6 → `0001` / `000001`).
- Listar devuelve siempre las tres entidades (0 por defecto).
- Longitud fuera de rango (0–12) → 400.

## Referencia: los parámetros de Hispatec

Como referencia de dominio (no copia), Hispatec gestiona los parámetros con una **tabla central
`Parametros`** de decenas de miles de filas por empresa/sección (clave/valor/tipo/descripción), más
`ParametrosEntorno` y **cientos de tablas `Configuracion*` tipadas** por subsistema (fiscal 347/349,
retenciones, VeriFactu, riesgo, auditoría, impresos/etiquetas/contadores, menús, integración con
terceros, cuentas de cierre/resultado, parametrización de cultivo…), y una **codificación por
segmentos/máscara** (`CodificacionArticulos`, `CodificacionConceptos`). Core toma la idea de parámetros
tipados por área, pero evita la bolsa genérica masiva. *Posible evolución futura: código por segmentos
(prefijo + máscara), no solo longitud.*
