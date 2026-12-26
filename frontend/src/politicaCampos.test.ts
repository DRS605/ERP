// Política de textos dentro de los campos (UI-1a), en las dos interfaces.
//
// Dentro de un campo NO va: ejemplos («Ej. …», «p. ej. …», valores de muestra), frases explicativas,
// instrucciones ni «Opcional». Solo se admite:
//   · el valor que toma el campo si se deja vacío, como dato (código siguiente, valor heredado o por defecto,
//     «Sin límite», «Automático», «Según reglas»…);
//   · la palabra «Buscar» o «Filtrar» en los buscadores;
//   · el nombre corto del campo en editores de filas sin etiqueta por campo (Descripción, Cantidad, Debe…).
// Tampoco van «(opcional)» ni paréntesis grises en las etiquetas: lo que sea información útil va en el icono «i».
// Cualquier texto nuevo dentro de un campo tiene que entrar en estas listas de forma consciente.
import { describe, expect, it } from "vitest";
import clasica from "../../src/AlxorCore.Api/wwwroot/index.html?raw";

const fuentesReact = import.meta.glob(["./pages/*.tsx", "./components/*.tsx", "!./**/*.test.tsx"], {
  query: "?raw",
  import: "default",
  eager: true,
}) as Record<string, string>;

const PERMITIDOS = new Set([
  // Buscadores
  "Buscar", "Filtrar",
  // Valor que toma el campo vacío
  "Automático", "Heredado", "Según reglas", "Según ficha", "Sin límite", "Sin mínimo", "Todos", "Catálogo",
  "Domicilio de la empresa", "Domicilio del cliente",
  // Nombre corto del campo en editores de filas o campos sin etiqueta propia
  "Descripción", "Cantidad", "Precio", "Descuento", "Debe", "Haber", "Cuenta", "Concepto", "Días", "Alto", "Ancho", "Fondo",
  "Categoría", "Eje", "Valor", "Nombre", "Fórmula", "Referencia", "Ref. proveedor", "Importe en divisa",
  "Tasa de origen", "Cuenta de IVA", "Cuenta de recargo", "Cuenta de gasto o ingreso", "Nombre del proveedor", "Cultivo",
]);

// Expresiones (texto exacto) cuyo valor es un dato: el código siguiente, el valor efectivo, el de por defecto…
const DINAMICOS_REACT = new Set(['p.proveedorId ? "Según ficha" : undefined', "siguienteCodigo", "forma ? undefined : siguienteCodigo", "a.valorEfectivo ? `(${a.valorEfectivo})` : undefined"]);
const DINAMICOS_CLASICA = new Set([
  "${cpEscapar(a.valorEfectivo||a.valorPorDefecto)}",
  "${defecto}",
  "${def}",
  "${ph||'Buscar'}",
  '${seg==="Serie"?"Nº de serie":"Lote"}',
]);

/** Valores de placeholder de un .tsx: literales ("…") y expresiones ({…}, con llaves equilibradas). */
function placeholdersReact(fuente: string): string[] {
  const res: string[] = [];
  const re = /placeholder=/g;
  let m: RegExpExecArray | null;
  while ((m = re.exec(fuente))) {
    let i = m.index + m[0].length;
    if (fuente[i] === '"') {
      const fin = fuente.indexOf('"', i + 1);
      res.push(fuente.slice(i + 1, fin));
    } else if (fuente[i] === "{") {
      let prof = 0;
      const ini = i;
      for (; i < fuente.length; i++) {
        if (fuente[i] === "{") prof++;
        else if (fuente[i] === "}" && --prof === 0) break;
      }
      res.push("{" + fuente.slice(ini + 1, i).trim() + "}");
    } else res.push(fuente.slice(i, i + 40));
  }
  return res;
}

/** Valores de placeholder de la interfaz clásica (atributos con comillas dobles; ${…} con llaves equilibradas). */
function placeholdersClasica(fuente: string): string[] {
  const res: string[] = [];
  const re = /placeholder=(["'])/g;
  let m: RegExpExecArray | null;
  while ((m = re.exec(fuente))) {
    let i = m.index + m[0].length;
    let valor = "";
    while (i < fuente.length && fuente[i] !== m[1]) {
      if (fuente.startsWith("${", i)) {
        let prof = 0;
        const ini = i;
        for (; i < fuente.length; i++) {
          if (fuente[i] === "{") prof++;
          else if (fuente[i] === "}" && --prof === 0) break;
        }
        valor += fuente.slice(ini, i + 1);
        i++;
      } else valor += fuente[i++];
    }
    res.push(valor);
  }
  return res;
}

const admitidoReact = (v: string) =>
  v.startsWith("{") ? DINAMICOS_REACT.has(v.slice(1, -1)) || PERMITIDOS.has(v.slice(1, -1).replace(/^"|"$/g, "")) : PERMITIDOS.has(v);
const admitidoClasica = (v: string) => (v.includes("${") ? DINAMICOS_CLASICA.has(v) : PERMITIDOS.has(v));

describe("Textos dentro de los campos", () => {
  it("la interfaz React no lleva ejemplos ni frases dentro de los campos", () => {
    expect(Object.keys(fuentesReact).length).toBeGreaterThan(50);
    const malos = Object.entries(fuentesReact).flatMap(([fichero, fuente]) =>
      placeholdersReact(fuente).filter((v) => !admitidoReact(v)).map((v) => `${fichero}: ${v}`),
    );
    expect(malos).toEqual([]);
  });

  it("la interfaz clásica no lleva ejemplos ni frases dentro de los campos", () => {
    const valores = placeholdersClasica(clasica);
    expect(valores.length).toBeGreaterThan(20);
    expect(valores.filter((v) => !admitidoClasica(v))).toEqual([]);
    // Los asignados por código y los buscadores con lista desplegable
    const asignados = [...clasica.matchAll(/\.placeholder\s*=\s*([^;]+);/g)].map((m) => m[1].trim());
    expect(asignados).toEqual(["sel.dataset.ph||'Buscar'"]);
    const combos = [...clasica.matchAll(/comboHtml\('[^']*','[^']*',[^,]*,'([^']*)'/g)].map((m) => m[1]);
    expect(combos.length).toBeGreaterThan(0);
    expect(combos.filter((v) => !PERMITIDOS.has(v))).toEqual([]);
    // Los filtros de las listas llevan etiqueta y nada dentro
    expect(clasica).not.toMatch(/\bph:\s*["']/);
  });

  it("ninguna etiqueta dice «(opcional)» ni lleva paréntesis grises", () => {
    for (const [fichero, fuente] of Object.entries(fuentesReact)) {
      expect(fuente, fichero).not.toMatch(/<label[^>]*>[^<]*\(opcional\)/i);
    }
    expect(clasica).not.toMatch(/<label[^>]*>[^<]*\(opcional\)/i);
    expect(clasica).not.toMatch(/<label[^>]*>[^<]*<span class="muted"[^>]*>\s*[(—]/);
  });

  it("nada de ejemplos en ningún texto de campo", () => {
    const todos = [...Object.values(fuentesReact).flatMap(placeholdersReact), ...placeholdersClasica(clasica)];
    expect(todos.filter((v) => /\b(Ej\.|p\. ?ej\.|por ejemplo|Escribe|Pega aquí)/i.test(v))).toEqual([]);
  });
});
