// Copia la FUENTE ÚNICA de tokens (src/styles/tokens.css) a la raíz web del host .NET,
// para que la interfaz clásica (wwwroot/index.html) los consuma vía <link href="/tokens.css">.
// Así las dos interfaces no pueden divergir: solo se edita src/styles/tokens.css.
//
// También publica la letra de la aplicación (Lato, de @fontsource/lato) para la clásica:
// copia los ficheros a wwwroot/fonts y escribe wwwroot/fuentes.css con sus @font-face. La
// interfaz React importa los mismos CSS del paquete (main.tsx), así que las dos usan la misma
// letra, servida por la propia aplicación: no depende de internet (se instala en servidores
// de cliente).
//
// Se ejecuta solo (prebuild) al construir la SPA, y a mano con `npm run sync:tokens`.
import { copyFileSync, existsSync, mkdirSync, readFileSync, readdirSync, rmSync, writeFileSync } from "node:fs";
import { dirname, resolve } from "node:path";
import { fileURLToPath } from "node:url";

const aqui = dirname(fileURLToPath(import.meta.url));
const wwwroot = resolve(aqui, "../../src/AlxorCore.Api/wwwroot");

const aviso = (fuente) => `/* GENERADO — no editar a mano. Fuente: ${fuente} (npm run sync:tokens). */\n`;

// 1) Tokens.
const tokens = resolve(aqui, "../src/styles/tokens.css");
mkdirSync(wwwroot, { recursive: true });
writeFileSync(resolve(wwwroot, "tokens.css"), aviso("frontend/src/styles/tokens.css") + readFileSync(tokens, "utf8"));
console.log(`tokens → ${resolve(wwwroot, "tokens.css")}`);

// 2) Letra. Los mismos estilos que importa main.tsx (normal y cursiva, 400 y 700; latín y latín extendido).
const ESTILOS_LETRA = ["400.css", "400-italic.css", "700.css", "700-italic.css"];
const paquete = resolve(aqui, "../node_modules/@fontsource/lato");
if (!existsSync(paquete)) {
  throw new Error("Falta @fontsource/lato: ejecuta npm install en frontend/.");
}
const destinoLetra = resolve(wwwroot, "fonts");
rmSync(destinoLetra, { recursive: true, force: true });
mkdirSync(destinoLetra, { recursive: true });
const usados = new Set();
const css = ESTILOS_LETRA.map((f) =>
  readFileSync(resolve(paquete, f), "utf8")
    // Solo woff2 (todos los navegadores actuales); la clásica los pide a /fonts/.
    .replace(/src: url\(\.\/files\/([^)]+\.woff2)\) format\('woff2'\)(, url\([^)]+\) format\('woff'\))?/g, (_, fichero) => {
      usados.add(fichero);
      return `src: url(/fonts/${fichero}) format('woff2')`;
    }),
).join("\n");
for (const fichero of usados) {
  copyFileSync(resolve(paquete, "files", fichero), resolve(destinoLetra, fichero));
}
const licencia = readdirSync(paquete).find((f) => /^LICENSE/i.test(f));
if (licencia) copyFileSync(resolve(paquete, licencia), resolve(destinoLetra, "LICENSE-Lato.txt"));
writeFileSync(resolve(wwwroot, "fuentes.css"), aviso("@fontsource/lato (frontend/scripts/sync-tokens.mjs)") + css + "\n");
console.log(`letra → ${destinoLetra} (${usados.size} ficheros) y ${resolve(wwwroot, "fuentes.css")}`);
