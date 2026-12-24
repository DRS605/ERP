// Redacción de las pantallas, en las dos interfaces: términos de gestión, sin títulos ni notas coloquiales.
//
// Los títulos, columnas y campos son nombres («Destino», «Importe», «Pendiente»), no preguntas ni frases
// («A dónde va», «Cuánto», «Lo que queda»). Los avisos dicen lo que ocurre y qué hacer, sin explicar lo evidente.
// Si un texto correcto cae aquí, se añade a ADMITIDOS de forma consciente.
import ts from "typescript";
import { describe, expect, it } from "vitest";
import clasica from "../../src/AlxorCore.Api/wwwroot/index.html?raw";

const fuentes = import.meta.glob(["./pages/*.{ts,tsx}", "./components/*.{ts,tsx}", "./lib/*.{ts,tsx}", "!./**/*.test.*", "!./**/*.fixture.*"], {
  query: "?raw",
  import: "default",
  eager: true,
}) as Record<string, string>;

const RETIRADOS: [string, RegExp][] = [
  ["pregunta como título", /^(A quién|A dónde|De dónde|Dónde|Quién|Qué|Cuánto|Cuánta|Cuántos|Cuántas|Cuándo|Cómo|Por qué|Para qué|Con qué|Desde cuándo)\b[^¿?]*$/],
  ["«Lo que…» como título", /^(Lo|Los|Las) que\b/],
  ["«La del cliente», «El de su régimen»", /^(El|La|Los|Las) (de|del) (cliente|proveedor|artículo|la ficha|la empresa|la familia|su|cada|quien|toda|todo|por defecto)\b/],
  ["verbo como título", /^(Suyo|Suya|Hay|Lleva|Llevan|Queda|Quedan|Unos|Unas|Va|Van|Salen|Entran|Sobran|Se (vende|venden|compra|compran|sirve|ve|ven|fabrica|puede))$/],
  ["nombre retirado", /cargos? (y|o) abonos?/i],
  ["«aún no hay»", /\b(aún|todavía) no (hay|tiene|se ha|has)\b/i],
  ["«a mano»", /\ba mano\b/i],
  ["«elige», «escribe», «pon»", /(^|[.:;,] )(elige|escribe|pon|ponlo|ponla|haz|quítalo|quítala)\b/i],
  ["«se le paga», «se le debe»…", /\b[Ss]e (le|les) (paga|pagan|debe|deben|compra|vende|factura|manda|dice)\b/],
  ["coloquial", /\b(cajón|un clic|no lo ve|no lo ven|de sobra|al revés|está bien copiado|no cuadran?|nos? encargamos|ponemos nosotros)\b/i],
];

const ADMITIDOS = new Set<string>(["elige-informe", "Suyo"]);

/** Textos que ve quien usa la pantalla: los de JSX y las cadenas con alguna palabra. */
function textos(codigo: string, archivo: string): string[] {
  const res: string[] = [];
  const anotar = (t: string) => {
    const limpio = t.replace(/\s+/g, " ").trim();
    if (/\p{L}{3}/u.test(limpio)) res.push(limpio);
  };
  const ver = (n: ts.Node) => {
    if (ts.isJsxText(n)) anotar(n.text);
    else if (ts.isStringLiteral(n) || ts.isNoSubstitutionTemplateLiteral(n)) anotar(n.text);
    else if (ts.isTemplateExpression(n)) anotar(n.head.text + n.templateSpans.map((s) => `…${s.literal.text}`).join(""));
    ts.forEachChild(n, ver);
  };
  ver(ts.createSourceFile(archivo, codigo, ts.ScriptTarget.Latest, true, archivo.endsWith(".tsx") ? ts.ScriptKind.TSX : ts.ScriptKind.TS));
  return res;
}

/** Los de la interfaz clásica, que escribe HTML dentro de sus cadenas: cada trozo entre etiquetas. */
function textosClasica(html: string): string[] {
  const res: string[] = [];
  for (const m of html.matchAll(/<script(?![^>]*src)[^>]*>([\s\S]*?)<\/script>/g)) {
    for (const t of textos(m[1]!, "clasica.ts")) res.push(...t.split(/<[^>]*>/).map((x) => x.trim()).filter(Boolean));
  }
  const fuera = html.replace(/<(script|style)[^>]*>[\s\S]*?<\/\1>/g, "");
  for (const m of fuera.matchAll(/>([^<>]+)</g)) res.push(m[1]!.replace(/\s+/g, " ").trim());
  return res;
}

const retirados = (lista: string[]) =>
  [...new Set(lista)].filter((t) => !ADMITIDOS.has(t)).flatMap((t) => {
    const por = RETIRADOS.find(([, re]) => re.test(t));
    return por ? [`${por[0]}: ${t.slice(0, 160)}`] : [];
  });

describe("Vocabulario de las pantallas", () => {
  it("las pantallas usan términos de gestión", () => {
    const mal = Object.entries(fuentes).flatMap(([archivo, codigo]) => retirados(textos(codigo, archivo)).map((t) => `${archivo} · ${t}`));
    expect(mal).toEqual([]);
  });

  it("las de la interfaz clásica también", () => {
    expect(retirados(textosClasica(clasica))).toEqual([]);
  });
});
