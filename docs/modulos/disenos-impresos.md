# Diseños de impresos

El presupuesto, el pedido, el albarán, la factura y la devolución de venta se dibujan a partir de un **diseño**: qué bloques llevan, dónde y con qué datos. Sin un
diseño propio salen con el **estándar**, que es también el punto de partida para hacer otro.

El ticket (80 mm), la carta de porte y el DeCA, los recibos y los listados no usan diseños: ver `documentos.md`.

## Cómo es un diseño

`Documentos/Disenos/Diseno.cs`. Se guarda en JSON (`EnJson` / `DeJson`).

- **Hoja**: A4, A5 o carta, vertical u horizontal, márgenes en milímetros, tamaño de letra, color de lo destacado (o el de la empresa) y marca de agua.
- **Cabecera** y **pie**: franjas que salen en todas las páginas, solo en la primera o solo en las siguientes.
- **Cuerpo**: franjas que siguen a lo largo de las páginas. Una franja puede ir junta, sin partirse entre dos.
- Cada **franja** tiene hasta 6 columnas, con su ancho en proporción o en milímetros, y cada columna, los elementos uno debajo de otro.
- Cualquier franja o elemento puede llevar una **condición**: solo sale si se cumple.

| Elemento | Qué escribe |
|---|---|
| Texto | Texto con campos y fórmulas entre llaves. Un renglón cuyos campos están todos vacíos no sale |
| Datos | Varios datos con su rótulo, en recuadro, en renglones o como sumas. Uno vacío no sale |
| Tabla | Líneas, vencimientos o cuadro de impuestos, con las columnas que se elijan: ancho, alineación, formato, detalle debajo, suma, grupos con subtotal y filtro |
| Imagen | El logotipo o una imagen propia (PNG o JPG) |
| Código | QR, Code 128 o EAN-13 con el dato que se elija |
| Raya, espacio, salto de página, firma | |
| Emisor, título, cliente, impuestos, totales, vencimientos, cuenta de cobro | Los bloques del estándar, ya montados |
| QR tributario, avisos, menciones, contravalor | Lo que la ley pide en una factura |

Todo máximo: 150 elementos, 16 columnas por tabla, 60 datos por bloque.

## Campos y fórmulas

Los campos de cada documento están en `CamposDeImpreso` (documento, comercial y transporte, pago, importes, cliente, empresa, líneas, artículo de la línea,
vencimientos y cuadro de impuestos). A ellos se suman los **campos personalizados** de clientes (`Cliente.Campo.clave`), artículos (`Linea.Articulo.Campo.clave`)
y facturas (`Campo.clave`).

Las fórmulas (`Nucleo/Formulas`) se escriben como en una hoja de cálculo en español, con `;` entre los datos:

```
{SI(Total > 1000; "Pedido grande"; "")}
{SUMA(Linea.Cantidad * Linea.Articulo.PesoBruto)} kg
{LETRAS(Total)}
{Fecha + 30}
{LISTA(Linea.Lotes; ", ")}
```

- Operadores: `+ - * / & = <> < > <= >=` y paréntesis. Una fecha más un número son días.
- Condiciones: `SI`, `Y`, `O`, `NO`, `VACIO`. Números: `REDONDEAR`, `ENTERO`, `ABS`, `MAYOR`, `MENOR`, `LETRAS`. Textos: `TEXTO`, `UNIR`, `MAYUSCULAS`, `MINUSCULAS`, `IZQUIERDA`,
  `DERECHA`, `EXTRAE`, `SUSTITUIR`, `LARGO`. Fechas: `HOY`, `DIA`, `MES`, `NOMBRE.MES`, `NOMBRE.DIA`, `FIN.MES`, `SUMAR.MESES`. Tablas: `SUMA`, `PROMEDIO`, `MAXIMO`, `MINIMO`,
  `CONTAR`, `LISTA`.
- El resultado conserva el formato de los campos: un importe por dos sigue siendo un importe. Dividir por cero o calcular con un dato vacío no escribe nada.
- Para escribir una llave se pone dos veces: `{{`.

## Idiomas

El documento sale en el idioma del cliente. Los textos del estándar ya están traducidos; los propios se traducen en el diseño (`Traducciones`, por idioma) y, sin traducción, salen
como están escritos.

## Revisión

`RevisorDeDisenos` dice qué está mal y en qué elemento: fórmulas, medidas, colores, imágenes que ya no están, tablas fuera del cuerpo, y que lo que lleva cabe en la hoja (se dibuja
el documento de ejemplo, corto y largo).

En una **factura** exige además, sin condiciones que lo oculten, lo que mandan los arts. 6 y 15 del RD 1619/2012 y la Orden HAC/1177/2024: clase de documento, número y fecha; datos de
la empresa y del cliente con su domicilio; fecha de la operación; líneas con descripción, cantidad, precio y descuento; cuadro de impuestos; totales; avisos (rectificación, anulación);
menciones; contravalor en euros; y el QR tributario en la cabecera de la primera página, en una columna de 34 mm como mínimo. Cada bloque se puede sustituir por un texto o unos datos
con los mismos campos.

## Al imprimir

Un documento nunca se queda sin imprimir por su diseño. Si algo que tenía que ir junto no cabe en una página, se parte; y si aun así no cabe, sale con el estándar y se avisa.

`IMotorImpresos.VistaPrevia` devuelve cada página dibujada (SVG) con el sitio exacto de cada elemento: se dibuja un fondo de un color distinto detrás de cada uno, se leen sus medidas y se
quita.

## Pruebas

- `FormulasTests`: lectura, cálculo, formatos y errores con su posición.
- `ImpresosTests`: los cinco estándar, todos los campos y todos los elementos impresos, cada reparo del revisor, lo obligatorio de una factura, el diseño que no cabe y los idiomas.
- `FacturaImpresaLegalTests`: el texto del PDF real.
