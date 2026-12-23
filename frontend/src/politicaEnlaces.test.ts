// Un enlace del navegador (<a href="/facturas/…/pdf">) no lleva la sesión: el servidor responde 401 y se abre una página en blanco. Los documentos se piden
// con `api.archivo` (por ejemplo, `descargarListado`), y las pantallas se enlazan con `Enlace` o con el router.
import { expect, it } from "vitest";

const fuentes = import.meta.glob(["./**/*.tsx", "!./**/*.test.tsx"], { query: "?raw", import: "default", eager: true }) as Record<string, string>;

it("ningún enlace apunta directamente a una ruta de la API", () => {
  expect(Object.keys(fuentes).length).toBeGreaterThan(50);
  const malos = Object.entries(fuentes).flatMap(([archivo, codigo]) => [...codigo.matchAll(/(?:href|src)=\{`\/[^`]*`\}|window\.open\(`\/[^`]*`/g)].map((m) => `${archivo}: ${m[0]}`));
  expect(malos).toEqual([]);
});
