# Interfaz web (SPA React + Vite + TypeScript)

La interfaz de ALXOR Core está migrando de un único `index.html` de JavaScript a mano a una
**SPA real** con framework, build y tests. Esta primera entrega establece **toda la fundación** y un
**slice vertical probado** (login → inicio → clientes → facturas); el resto de pantallas se migran
después siguiendo el mismo patrón. La interfaz clásica sigue funcionando en la raíz durante la
transición.

## Dónde vive

- **Código fuente**: `frontend/` (proyecto Vite). No se toca desde el backend.
- **Build**: `npm run build` compila y emite a `src/AlxorCore.Api/wwwroot/app/`, que el host .NET
  sirve como estáticos. Se **versiona el resultado del build** para que el despliegue de .NET no
  dependa de Node (el build de Node solo hace falta al desarrollar/compilar la SPA).
- **Rutas**: la SPA se sirve bajo **`/app`** (con enrutado en el cliente y *fallback* a
  `app/index.html`); la interfaz clásica permanece en `/`. Un enlace en cada una lleva a la otra.

## Puesta en marcha (desarrollo)

```bash
cd frontend
npm install
npm run dev        # servidor de desarrollo con proxy a la API en http://localhost:5080
npm run test       # pruebas (Vitest)
npm run typecheck  # comprobación de tipos (tsc)
npm run build      # build de producción → wwwroot/app
```

En producción se sirve el build ya compilado; basta con `dotnet run` en la API.

## Arquitectura de la SPA

- **React 18 + TypeScript en modo estricto** (`noUnusedLocals`, `noUnusedParameters`, etc.).
- **Enrutado**: `react-router-dom` con `basename="/app"`; rutas protegidas que redirigen a `/login`
  si no hay sesión.
- **Cliente API tipado** (`src/lib/api.ts`): añade el token Bearer, serializa el cuerpo y normaliza
  los errores como `ApiError` (con `status` y el `title` del *problem details*). Se construye con
  `fetch` y el proveedor de token **inyectables**, para poder probarlo sin red.
- **Sesión** (`src/lib/sesion.ts` + `auth.tsx`): login → selección de empresa → token con empresa
  activa, persistido en `localStorage`. El cambio de empresa reemite el token (aislamiento
  multiempresa, igual que en la interfaz clásica).
- **Componentes reutilizables**: `Shell` (marco por áreas, ver abajo), `Ficha` (página completa con
  pestañas), `Modal`, `DataTable`, y un sistema de avisos (`toast`). Todo con los **tokens de diseño** de la marca
  (estilo B «Puesto de mando»: marino, ámbar y azul de enlace, letra Lato) en `src/styles/tokens.css`,
  incluido el tema oscuro. Sin frases dentro de los campos (ver `docs/decision-frontend.md`, punto 7).
- **Formato** (`src/lib/format.ts`): euros y fechas en español, deterministas (sin depender de los
  datos de ICU del entorno).
- **Día de hoy** (`src/lib/hoy.ts`): el de la empresa, que llega en `zona` con la sesión. Ninguna pantalla lo saca de `new Date()`
  (lo vigila `politicaFechas.test.ts`, también en la interfaz clásica y el portal). Ver `docs/modulos/organizacion.md`.

## Marco y navegación (estilo B, UI-1b)

- **Rutas** en `src/rutas.tsx` (`RUTAS_PANTALLAS`); `App.tsx` solo distingue login, la ficha embebida y
  el marco (`<Shell rutas={…}>` para cualquier otra dirección; una desconocida lleva a `/inicio`).
- **Mapa de áreas** en `src/lib/navegacion.ts`: áreas del carril, grupos del submenú y sus entradas
  (una pantalla puede estar en varias áreas: se queda la que eligió la persona). De ahí salen también los
  nombres de las pestañas y la lista de «Ir a…».
- **Pestañas de trabajo** (`components/PestanasTrabajo.tsx`): una por pantalla (la clave es el primer
  tramo de la ruta: `/clientes` y `/clientes/{id}` comparten pestaña). Cada pestaña pinta su pantalla con
  `useRoutes(rutas, destino)` y **sigue montada, oculta**, al pasar a otra; una restaurada de la sesión
  no se monta hasta que se elige. Dentro de una pantalla, `usePestanaVisible()` dice si se ve (los atajos
  de teclado solo actúan en la visible) y `useTituloPestana(titulo)` rotula su pestaña.
- **Ir a… (Ctrl K)**: `components/BuscadorGlobal.tsx`.
- **Fichas de una lista a página completa** (`lib/ruta.tsx`):
  - `useFichaDeLista(lista, { cargar, completar?, alFallar? })` guarda la ficha abierta (registro o alta,
    número de apertura y consulta) y da `abrir`, `cerrar`, `ruta` y `navegacion(filas)`;
  - `<RutaFicha base="/clientes" {...ruta} />` la sincroniza con la dirección en los dos sentidos (va
    siempre en la misma posición del árbol, también con la ficha abierta); fuera de un router no hace
    nada, así las pruebas de una pantalla suelta no necesitan router;
  - `<FichaEnPagina {...navegacion(filtrados)}>` pinta la `Ficha` a página completa con anterior/siguiente
    y deja la lista donde estaba al cerrarla. Sin ese envoltorio (ficha embebida en la clásica) la `Ficha`
    sigue siendo un diálogo.
- `useConsulta()` lee la consulta de la dirección (vacía sin router): `?pestana=` en las fichas,
  `?categoria=`/`?informe=` en Informes.

## Listas (UI-1c)

Todas las listas usan `components/DataTable.tsx`; la lógica sin React (valor de cada celda, orden,
filtros, CSV) está en `lib/tabla.ts`.

- **Columna** (`Columna<T>`): `clave`, `titulo`, `render` y, si hace falta:
  - `numerica` (alinea a la derecha y filtra como importe);
  - `valor(fila)`: con qué se ordena, filtra, suma y exporta. Sin él se usa el **texto que se ve** en la
    celda (los elementos HTML; los componentes no se recorren): «1.272,00 €» y «21%» como números en las
    columnas numéricas, «01/09/2026» como fecha y «—» como vacío. Hace falta cuando la celda junta varias
    cosas (nombre con la marca «De baja», vencimiento con «2 plazos») o lo que se ve no es el dato (riesgo
    con límite);
  - `filtro`: `"opciones"` para un desplegable con los valores presentes (estados, tipos), `"numero"`,
    `"fecha"`, `"texto"` o `false`; sin él se deduce (número, fecha si todos lo son, texto);
  - `suma(total)`: pinta el total de lo que se ve en el pie (`(t) => eur(t)`);
  - `sinOrden`, `sinExportar`. Una columna **sin título** (botones de la fila) no ordena, no filtra ni se
    exporta;
  - `ocultaConVista`: se quita mientras la vista rápida está abierta, para dejarle sitio (lo que enseña ya
    sale en el panel); se sigue exportando.
- **Tabla**: `columnas`, `filas`, `claveFila`, `onFila`, `vacio`, `nombres={["factura", "facturas"]}`
  (recuento y nombre del CSV), `exportarComo`, `totalEnServidor` (lista que trae solo una parte),
  `sinHerramientas`, `vistaRapida(fila)` y `etiquetaFila(fila)`.
- **`useTabla(columnas, filas)`** en la página, y `<DataTable tabla={tabla} …>`, cuando la página necesita
  las filas como se ven (`tabla.visibles`) o conservar orden y filtros mientras la lista no está montada:
  así lo hacen las listas con ficha a página completa (`<FichaEnPagina {...navegacion(tabla.visibles)}>`).
- Con `vistaRapida`, el clic en una fila abre el panel lateral y el doble clic, Intro o «Abrir ficha»
  abren la ficha; sin ella, el clic abre la ficha como siempre. En pantallas de 860 px o menos no hay
  sitio para el panel y el clic abre la ficha directamente. El panel se queda pegado arriba al desplazar
  la lista y, si su contenido no cabe, se desplaza él.
- **Vista rápida de clientes y proveedores** (`components/VistaRapidaTercero.tsx`): estado, código, NIF y
  domicilio; bloqueos y avisos vigentes con su motivo; contacto del sujeto (teléfonos, correos con su uso,
  web y persona principal, con enlaces de llamada y correo); ventas o compras del ejercicio con la variación
  frente al mismo periodo del año anterior, lo pendiente de cobro o pago y la última factura
  (`GET /clientes/{id}/actividad`, `/proveedores/{id}/actividad`); en el cliente, riesgo y condiciones
  (forma de pago, comercial, tarifa, pronto pago, portes, Incoterm, régimen de IVA, recargo); en el
  proveedor, condiciones de compra y fiscal (régimen, IVA por defecto, retención, criterio de caja); y las
  últimas facturas con lo que queda de cada una. Los nombres de los maestros se leen una vez, al abrir la
  primera vista. Las listas añaden la columna «Ventas {año}» / «Compras {año}» (`GET /clientes/actividad`,
  `/proveedores/actividad`), que se ordena, filtra y suma; sin permiso para leer facturas o gastos, ni la
  columna ni la parte de actividad salen.

## Pantallas migradas en esta entrega

- **Login** con selección de empresa.
- **Inicio**: KPIs de facturación.
- **Clientes**: listado + alta/edición.
- **Facturas**: listado + detalle (con enlaces a PDF y Facturae).

## Pruebas

`Vitest` + `@testing-library/react` (entorno `jsdom`):

- **`format`**: euros con separador de miles y decimal, fechas ISO→DD/MM/AAAA, cantidades.
- **`api`**: añade el Bearer, serializa el cuerpo, no añade cabecera sin token, lanza `ApiError` con
  `status`, y no parsea en `204`.
- **`DataTable`** y **`lib/tabla`**: estado vacío y clic de fila; orden, filtros por columna (texto,
  importes, fechas, opciones y no válidos), recuento, totales, CSV, teclado, vista rápida y `useTabla`.

### Pruebas de la interfaz clásica

`src/test/interfazClasica.ts` carga el `index.html` clásico real (import `?raw`) en un iframe del jsdom
de vitest, que ejecuta su script, y sustituye la red por respuestas preparadas en cada prueba. Las
pruebas pulsan los botones de verdad: el `onclick` inline se compila y resuelve la función global como
en el navegador, y se comprueba la ruta pedida y el modal abierto. Además analiza el script con el
parser de TypeScript para exigir que:

- no haya dos funciones (ni variables) globales con el mismo nombre: en un script clásico la última
  sustituye a la primera sin ningún error;
- cada manejador `on…="…"` llame a una función que existe.

Al poner datos de la fila en un `onclick`, el valor se escribe como literal JSON escapado para HTML:
`onclick="f(${cpEscapar(JSON.stringify(valor))})"`. Con `'${cpEscapar(valor)}'` un apóstrofo vuelve a
ser `'` al leer el atributo y rompe el JavaScript.

## Fichas abiertas desde la interfaz clásica

Cuando una pantalla clásica se retira a favor de la React pero su lista sigue en la clásica, la ficha
React se abre encima de ella en un marco (`iframe`) del mismo origen. Primer caso: cliente y proveedor
(T5c, ver `docs/modulos/terceros.md`).

- **Ruta sin menú:** `/ficha/:entidad/:id` (`FichaEmbebida.tsx`), fuera del `Shell`. Dentro de un marco
  pone `<html class="embebida">` (fondo transparente: se ve la pantalla clásica detrás) y avisa a la
  clásica; abierta sola, al terminar vuelve a la lista React.
- **Avisos** (`src/lib/marco.ts`): `avisarMarco(accion, {mensaje, id})` envía
  `{tipo:"alxor.ficha", accion, …}` a `window.parent` solo para el propio origen. Acciones: `guardada`,
  `cambio`, `cerrada`, `sin-sesion`.
- **Sesión:** la clásica escribe la suya en `localStorage["alxor.sesion"]` antes de crear el marco y la
  restaura al cerrarlo.
- **Cabeceras:** el servidor permite enmarcar solo desde el propio origen (`X-Frame-Options: SAMEORIGIN`,
  `Content-Security-Policy: frame-ancestors 'self'`).

## Plan de migración del resto

Cada pantalla clásica se reimplementa como una página React que reutiliza el cliente API, el
`DataTable`, el `Modal` y los tokens ya existentes; no hace falta tocar el backend. Orden sugerido
por tráfico: productos, TPV/tickets, gastos y proveedores, tesorería (cobros/pagos), informes y
análisis de gestión, contabilidad e inmovilizado, y las pantallas de administración (series,
usuarios, divisas, aprobaciones, integraciones, ajustes). Cuando la SPA alcance paridad, pasará a
servirse en la raíz y la interfaz clásica se retirará.
