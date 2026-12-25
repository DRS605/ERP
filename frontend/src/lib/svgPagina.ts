// El dibujo de una página, preparado para ponerlo dentro de la pantalla: varias páginas juntas repiten los mismos identificadores de recortes y degradados, y cada una tiene que usar los suyos.
// De paso se queda solo con lo que dibuja: nada que se ejecute ni que pida ficheros fuera.

const CON_CODIGO = new Set(["script", "foreignobject", "iframe", "style", "a", "animate", "set"]);
const DE_DENTRO = /^(#|data:image\/(png|jpe?g|webp);)/i;

/** Null si no es un dibujo que se pueda leer. */
export function prepararPagina(svg: string, prefijo: string): string | null {
  const documento = new DOMParser().parseFromString(svg, "image/svg+xml");
  const raiz = documento.documentElement;
  if (raiz.nodeName.toLowerCase() !== "svg" || documento.querySelector("parsererror")) return null;
  for (const e of [raiz, ...Array.from(raiz.querySelectorAll("*"))]) {
    if (CON_CODIGO.has(e.localName.toLowerCase())) {
      e.remove();
      continue;
    }
    for (const a of Array.from(e.attributes)) {
      const nombre = a.name.toLowerCase();
      if (nombre.startsWith("on")) e.removeAttribute(a.name);
      else if (nombre === "id") a.value = prefijo + a.value;
      else if (nombre === "href" || nombre === "xlink:href") {
        if (a.value.startsWith("#")) a.value = `#${prefijo}${a.value.slice(1)}`;
        else if (!DE_DENTRO.test(a.value)) e.removeAttribute(a.name);
      } else if (a.value.includes("url(")) {
        a.value = a.value.replace(/url\(\s*["']?([^)"']*)["']?\s*\)/g, (_, destino: string) => (destino.startsWith("#") ? `url(#${prefijo}${destino.slice(1)})` : "none"));
      }
    }
  }
  const [ancho, alto] = [raiz.getAttribute("width"), raiz.getAttribute("height")].map((m) => Number.parseFloat(m ?? ""));
  if (!raiz.getAttribute("viewBox") && ancho > 0 && alto > 0) raiz.setAttribute("viewBox", `0 0 ${ancho} ${alto}`);
  raiz.setAttribute("width", "100%");
  raiz.setAttribute("height", "100%");
  return new XMLSerializer().serializeToString(raiz);
}
