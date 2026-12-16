// Copia la FUENTE ÚNICA de tokens (src/styles/tokens.css) a la raíz web del host .NET,
// para que la interfaz clásica (wwwroot/index.html) los consuma vía <link href="/tokens.css">.
// Así las dos interfaces no pueden divergir: solo se edita src/styles/tokens.css.
// Se ejecuta solo (prebuild) al construir la SPA, y a mano con `npm run sync:tokens`.
import { readFileSync, writeFileSync, mkdirSync } from "node:fs";
import { dirname, resolve } from "node:path";
import { fileURLToPath } from "node:url";

const aqui = dirname(fileURLToPath(import.meta.url));
const origen = resolve(aqui, "../src/styles/tokens.css");
const destino = resolve(aqui, "../../src/AlxorCore.Api/wwwroot/tokens.css");

const aviso =
  "/* GENERADO — no editar a mano. Fuente: frontend/src/styles/tokens.css (npm run sync:tokens). */\n";
const contenido = aviso + readFileSync(origen, "utf8");

mkdirSync(dirname(destino), { recursive: true });
writeFileSync(destino, contenido);
console.log(`tokens → ${destino}`);
