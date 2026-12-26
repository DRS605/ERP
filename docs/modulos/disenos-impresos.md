# Diseños de impresos

El presupuesto, el pedido, el albarán, la factura y la devolución de venta, y la petición de oferta, el pedido, el albarán y la devolución de compra, se dibujan a partir de un **diseño**: qué bloques llevan, dónde y con qué datos.
Sin un diseño propio salen con el **estándar**, que es también el punto de partida para hacer otro.

El ticket (80 mm), la carta de porte y el DeCA, los recibos y los listados no usan diseños: ver `documentos.md`.

## Cómo es un diseño

`Documentos/Disenos/Diseno.cs`. Se guarda en JSON (`EnJson` / `DeJson`).

- **Hoja**: A4, A5 o carta, vertical u horizontal, márgenes en milímetros, tamaño de letra, color de lo destacado (o el de la empresa) y marca de agua.
- **Cabecera** y **pie**: franjas (en la pantalla, «bandas») que salen en todas las páginas, solo en la primera o solo en las siguientes.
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
| Emisor, título, cliente (en compras, proveedor), impuestos, totales, vencimientos, cuenta de cobro | Los bloques del estándar, ya montados |
| QR tributario, avisos, menciones, contravalor | Lo que la ley pide en una factura |

Todo máximo: 150 elementos, 16 columnas por tabla, 60 datos por bloque.

## Campos y fórmulas

Los campos de cada documento están en `CamposDeImpreso` (documento, comercial y transporte, pago, importes, cliente o proveedor, entrega, empresa, líneas, artículo de la línea,
vencimientos y cuadro de impuestos). A ellos se suman los **campos personalizados** de clientes (`Cliente.Campo.clave`), proveedores (`Proveedor.Campo.clave`), artículos
(`Linea.Articulo.Campo.clave`) y facturas (`Campo.clave`).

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

El documento sale en el idioma del cliente o del proveedor. Los textos del estándar ya están traducidos; los propios se traducen en el diseño (`Traducciones`, por idioma) y, sin traducción, salen
como están escritos.

## Revisión

`RevisorDeDisenos` dice qué está mal y en qué elemento: fórmulas, medidas, colores, imágenes que ya no están, tablas fuera del cuerpo, y que lo que lleva cabe en la hoja (se dibuja
el documento de ejemplo, corto y largo).

En una **factura** exige además, sin condiciones que lo oculten, lo que mandan los arts. 6 y 15 del RD 1619/2012 y la Orden HAC/1177/2024: clase de documento, número y fecha; datos de
la empresa y del cliente con su domicilio; fecha de la operación; líneas con descripción, cantidad, precio y descuento; cuadro de impuestos; totales; avisos (rectificación, anulación);
menciones; contravalor en euros; y el QR tributario en la cabecera de la primera página, en una columna de 34 mm como mínimo. Cada bloque se puede sustituir por un texto o unos datos
con los mismos campos.

## Los diseños de una empresa

Cada empresa da de alta los suyos: a partir del estándar, copiando otro o importando un fichero. Se guardan en Organización (`organizacion.diseno_impreso`) y los gestiona
`GestionDisenos`.

- **Versiones**. Guardar un contenido distinto crea una versión, con su autor y una nota. Se conservan las 30 últimas y cualquiera se puede recuperar, que queda como una nueva.
- **Dos personas a la vez**. Se guarda indicando la versión que se abrió. Si entretanto alguien ha guardado otra, responde 409 `diseno.cambiado` y no se pierde ninguna.
- **Con errores** se guarda para seguir más tarde, pero ni se asigna ni se imprime. Uno asignado no puede guardarse con errores ni eliminarse.
- **Imágenes** propias: PNG o JPG, por su contenido y no por su extensión, hasta 2 MB y 5.000 píxeles de lado. Subir dos veces la misma no la repite, y una en uso no se elimina.
- **Exportar e importar**: un fichero JSON con el diseño y sus imágenes, para llevarlo a otra empresa u otra instalación.

### Asignación

`organizacion.asignacion_diseno` dice con qué diseño se imprime cada tipo de documento. Se aplica el primero que haya:

1. El del **cliente** del documento (en una factura, quien la paga; en los demás, quien recibe) o, en los de compra, el del **proveedor**.
2. El de su **serie**. Las rectificativas y los tickets impresos en A4 usan diseños de factura, y sus series pueden tener uno distinto.
3. El de la **empresa**.
4. El **estándar**.

Una serie, un cliente o un proveedor pueden quedar fijados al estándar aunque la empresa tenga otro. Al imprimir se puede pedir otro solo por esa vez: `?diseno=<id>` o `?diseno=estandar` en
los PDF, y `diseno` en las impresiones de varios. El correo y el portal usan el asignado.

`SelectorDeDisenos` lo resuelve y lee solo las fichas que nombra el diseño, una vez por petición, para imprimir cientos de documentos sin repetir consultas. Un campo
personalizado que se ha dado de baja después sale vacío.

### Pantalla

**Ajustes › Diseño de impresos** (`/disenos-impresos`), en tres apartados: los diseños, su asignación y las imágenes. Un diseño se abre a página completa (`DisenadorImpreso`):

- **En el centro, la página** tal como se imprime, dibujada por el servidor con el mismo motor del PDF. Se vuelve a pedir al dejar de cambiar. Cada elemento se selecciona con un clic y se
  arrastra a otro sitio: encima o debajo de otro, a su lado (una columna nueva) o entre dos franjas. Arriba se elige el documento con el que se ve (uno ficticio o cualquiera de la
  empresa), el idioma y el tamaño, y debajo salen los errores, con un enlace a su elemento.
- **A la izquierda**, los elementos y los campos, que se arrastran o se añaden con un clic detrás del seleccionado, y la **estructura**: todas las franjas y columnas, también lo que
  no sale con ese documento.
- **A la derecha**, las propiedades del elemento, de su banda o de la página. Cualquier texto admite campos y fórmulas: el botón *fx* abre el editor, con los campos, las funciones y
  el resultado con el documento de muestra.
- **Teclado**: Ctrl S guarda, Ctrl Z y Ctrl Y deshacen y rehacen, Ctrl D duplica, Supr quita y Alt con las flechas sube y baja el elemento seleccionado.
- **Más acciones**: asignación, versiones, traducciones (con la estándar a la vista), guardar con una nota o como otro diseño, exportar, volver al estándar y eliminar.

El diseño de una serie, el de cada cliente y el de cada proveedor se eligen también en su ficha, y «Imprimir con otro diseño», junto a *Imprimir* en los documentos y en las impresiones en bloque,
usa otro por esa vez. Mientras la empresa no tiene diseños propios, nada de esto aparece.

En el código: `lib/disenosImpresos.ts` (el modelo y todos los cambios, sin pantalla), `lib/historialDiseno.ts` (deshacer), `lib/soltarEnPagina.ts` (dónde cae lo que se arrastra),
`lib/svgPagina.ts` (el dibujo, sin código ni enlaces de fuera) y `lib/insertarFormula.ts`.

### API

Bajo `/disenos-impresos`. Ver la lista y las asignaciones requiere `factura.leer` o `compra.leer`; todo lo demás, el permiso `impreso.disenar` («Diseñar impresos»).

| Ruta | Qué hace |
|---|---|
| `GET /` · `GET /{id}` · `POST /` · `PUT /{id}` · `DELETE /{id}` | Lista, ficha con reparos y versiones, alta (`copiaDe` o `contenido`), cambios y baja |
| `GET /{id}/versiones/{n}` · `POST /{id}/versiones/{n}/recuperar` | Contenido de una versión, y recuperarla |
| `GET /{id}/exportar` · `POST /importar` | Fichero con sus imágenes (16 MB como máximo) |
| `GET /asignaciones?clienteId=&proveedorId=` · `PUT /asignaciones` | Asignar (`disenoId` null = estándar) o retirar la asignación (`quitar`) |
| `GET·POST /imagenes` · `GET·PUT·DELETE /imagenes/{id}` | Imágenes |
| `GET /definicion/{tipo}` | Elementos, campos, tablas, funciones, textos ya traducidos y diseño estándar de un documento |
| `POST /vista-previa` · `POST /pdf` | Páginas en SVG con el sitio de cada elemento, o el PDF, de un diseño sin guardar, con un documento real o con uno ficticio |
| `POST /formula` | Resultado de un texto con campos, una fórmula o una condición con los datos de un documento |

## Al imprimir

Un documento nunca se queda sin imprimir por su diseño. Si algo que tenía que ir junto no cabe en una página, se parte; y si aun así no cabe, sale con el estándar y se avisa.

`IMotorImpresos.VistaPrevia` devuelve cada página dibujada (SVG) con el sitio exacto de cada elemento: se dibuja un fondo de un color distinto detrás de cada uno, se leen sus medidas y se
quita.

## Pruebas

- `FormulasTests`: lectura, cálculo, formatos y errores con su posición.
- `ImpresosTests`: los seis estándar, todos los campos y todos los elementos impresos, cada reparo del revisor, lo obligatorio de una factura, el diseño que no cabe y los idiomas.
- `FacturaImpresaLegalTests`: el texto del PDF real.
- `DisenoImpresoTests` y `SelectorDeDisenosTests`: versiones, asignaciones, imágenes y qué diseño corresponde a cada documento.
- `disenosImpresos.test.ts` y `disenos-impresos.test.tsx`: los cambios de un diseño, deshacer, soltar en la página, el dibujo, y la pantalla entera.
- `DisenosImpresosTests`: la API entera, leyendo el PDF que sale: cliente, serie y empresa, correo, varios a la vez, campos personalizados, dos personas guardando, otra empresa y permisos. Los de compra, en `ImpresoPedidoCompraTests`.
