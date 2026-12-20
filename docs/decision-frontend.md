# Decisión de arquitectura de front-end (ADR)

Estado: **aceptada** · Fecha: 2026-12-16 · Ámbito: interfaz de usuario de Core Evolution

## Contexto

Core Evolution tiene hoy **dos** interfaces que conviven en el mismo binario .NET:

- **Interfaz clásica** — un único `src/AlxorCore.Api/wwwroot/index.html` (~6.700 líneas, un
  solo `<script>` en línea, sin empaquetador). Se sirve en la raíz (`/`). Cubre decenas de
  pantallas y es donde está casi todo el producto. Itera a una velocidad altísima (editar y
  recargar, sin build).
- **Interfaz React** — proyecto real en `frontend/` (Vite + React 18 + TypeScript estricto +
  Vitest + React Router). Se compila a `wwwroot/app` y se sirve bajo `/app`. Hasta ahora con
  pocas pantallas y, sobre todo, **sin estar integrada en el build**: `/app` servía un build
  viejo que se pudría, y los tokens de diseño estaban **duplicados** y divergían (el clásico en
  verde, el React en cian).

## Decisión

Adoptamos la **opción C (estrangulador / híbrido)**: la interfaz clásica se queda **funcionando**
y **todo lo nuevo o lo que se reescriba a fondo** se hace en React bajo `/app`, pantalla a
pantalla, sin un “día del cambio”. El peso se desplaza con el tiempo; nada obliga a parar la
entrega para “empatar” lo ya hecho.

Se descartan por ahora:

- **A (reescribir todo en React ya)** — es la respuesta “de libro” con equipo y tiempo, pero con
  un equipo pequeño y el valor real ya en el backend fiscal, retrasaría ingresos sin añadir valor
  de negocio directo.
- **B (invertir solo en el HTML clásico)** — válida y barata, pero escala peor con más manos y UIs
  complejas, y nos aleja del ecosistema React.

## Reglas de convivencia

1. **Qué va en React** (`/app`): pantallas **nuevas**; cualquier pantalla que haya que **reescribir
   a fondo**; y las **más usadas** cuando toque mejorarlas. Nada se migra “porque sí”.
2. **Qué se queda en clásico** (`/`): todo lo demás, hasta que cumpla el criterio anterior. No se
   duplica una pantalla en las dos interfaces.
3. **Tokens de diseño: fuente única.** Viven **solo** en `frontend/src/styles/tokens.css`
   (variables CSS de marca). El React los importa en el bundle; la interfaz clásica los consume en
   `/tokens.css`, que genera `npm run sync:tokens` (lo dispara `npm run build` por su `prebuild`).
   Al cambiar un color/radio/sombra se edita **ese** fichero y se ejecuta el sync. Los estilos base
   de React (botones, inputs…) van en `base.css` y **no** se comparten: el clásico tiene los suyos.
   El conmutador de paletas en vivo del clásico (Ajustes → Apariencia) sigue funcionando: pinta
   variables en línea sobre `<html>`, que prevalecen; la predeterminada es «Puesto de mando» (estilo B).
   La letra es **Lato** en las dos mitades, incluida en la aplicación: React la empaqueta con
   `@fontsource/lato` y el clásico la carga de `/fuentes.css` + `/fonts/`, que genera el mismo sync.
   El texto en color de acento usa `--accent-ink` (azul legible); `--accent` es el ámbar de relleno.
4. **Tema compartido.** Ambas mitades usan el mismo atributo y clave: `<html data-theme="dark">` y
   `localStorage["tema"]`. Como comparten origen, la preferencia de tema viaja entre las dos.
5. **Navegación entre mitades.** El clásico enlaza a la nueva interfaz (“Probar la nueva interfaz”)
   y el `Shell` de React enlaza de vuelta a la clásica (“← Interfaz clásica”).
6. **Mismo backend, misma sesión.** El React habla con los **mismos endpoints** (token Bearer en
   `localStorage`), sin API nueva. No se crean endpoints “para el front nuevo”.
7. **Textos dentro de los campos.** Nada de ejemplos, frases ni «Opcional» dentro de un campo, ni
   paréntesis grises en las etiquetas. Solo se admite el valor que toma el campo vacío (como dato), la
   palabra «Buscar»/«Filtrar» en buscadores y el nombre corto del campo en editores de filas sin
   etiqueta propia. Lo vigila `frontend/src/politicaCampos.test.ts` en las dos interfaces: un texto
   nuevo tiene que entrar en su lista de forma consciente.

## Anti-pudrición (integración del build)

La trampa del estrangulador es que la mitad nueva se quede obsoleta. Se evita por **dos** vías:

- **Imagen de producción** (`Dockerfile`): una etapa `node:22` compila la SPA y la incrusta en
  `wwwroot/app` **antes** de publicar. La imagen siempre lleva la SPA al día con el código.
- **CI** (`.github/workflows/ci.yml`): en cada push se hace `typecheck` + `vitest` + `build` de la
  SPA antes de los tests de .NET. Si la SPA no compila o sus tests fallan, el build cae.
- **Pruebas e2e** (job `e2e` + `frontend/e2e/`, Playwright): en cada push se publica la API, se
  arranca sobre un PostgreSQL limpio y se recorren las pantallas migradas de `/app` por la UI real
  (Familias → Productos → Tarifas, encadenando sus enganches). La suite es auto-sembrada: registra
  su usuario y crea su empresa por API, sin depender de datos preexistentes. Es la red que cubre la
  migración mientras avanza: romper una pantalla migrada tumba el build.

Para desarrollo local: `cd frontend && npm run dev` (con el backend en `:5080`; el proxy de Vite
reenvía `/api`, `/auth`, `/familias`, `/impuestos`, … y `/tokens.css`). Para ver la build
integrada, `npm run build` deja la SPA en `wwwroot/app` y el host .NET la sirve en `/app`.

## Cómo migrar una pantalla a React

1. Crear `frontend/src/pages/<Pantalla>.tsx` reutilizando `api` (cliente tipado), `DataTable`,
   `Modal`, `useToast` y los tokens. Sin texto auxiliar bajo el título; respetar márgenes; jerarquía
   de botones (primario/secundario).
2. Añadir la ruta en `src/rutas.tsx` y la entrada de menú en su área y grupo de `src/lib/navegacion.ts`.
   Si la pantalla es una lista con ficha, la ruta lleva el id opcional (`/clientes/:id?`) y la ficha se
   abre con `useFichaDeLista` + `RutaFicha` + `FichaEnPagina` (ver `docs/frontend-spa.md`).
3. Añadir su endpoint al `proxy` de `vite.config.ts` (solo para `npm run dev`).
4. Escribir su test en `frontend/src/pages/<Pantalla>.test.tsx` (Vitest + Testing Library).
5. Retirar la pantalla equivalente del clásico cuando la de React la sustituya (evitar duplicado).

## Pantallas migradas

- **Familias** (`/app/familias`): maestro de familias de artículos sobre `/familias` y `/impuestos`,
  con alta/edición/baja y árbol por indentación. Fue el piloto y sirve de plantilla.
- **Artículos / Productos** (`/app/productos`): catálogo sobre `/productos` y `/productos/buscar`,
  con búsqueda, filtro por familia y alta/edición. Engancha con Familias: el selector de familia
  hereda el IVA por defecto de la familia elegida (su `codigoIvaDefecto`), de modo que clasificar
  el artículo ya arrastra su fiscalidad.
- **Tarifas** (`/app/tarifas`): listas de precios en maestro-detalle sobre `/tarifas` y
  `/tarifas/{id}/precios`, con alta/edición de la tarifa y sus líneas de precio por artículo.
  Engancha con Productos: cada línea elige un artículo de `/productos` y parte de su precio de
  catálogo; el precio neto (precio − descuento) lo calcula el servidor.

Quedan fuera de esta primera migración de Productos las funciones avanzadas que el clásico ya cubre
(stock/movimientos, variantes, escandallo, multiproveedor, histórico de precios); se migrarán cuando
toque tocarlas, según la regla de este ADR.

## Consecuencias

- **A favor:** cero parón de entrega; se migra por valor/tráfico; riesgo técnico bajo (infra ya
  montada); la SPA no puede volver a pudrirse ni los tokens divergir.
- **En contra:** conviven dos paradigmas durante la transición — exige disciplina para no duplicar
  pantallas ni estilos. Estas reglas son el contrato para evitarlo.
