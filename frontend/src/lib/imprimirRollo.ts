// Manda un ticket, una factura de mostrador o un cierre de caja directo a la impresora: el mismo papel que su PDF, sin pasar por un visor de PDF.
import { api } from "./cliente";

/** La página que se imprime: 72 mm útiles de un rollo de 80 mm. */
export const paginaDeRollo = (svg: string) =>
  `<!doctype html><html lang="es"><head><meta charset="utf-8"><link rel="stylesheet" href="/fuentes.css"><style>@page{size:72mm auto;margin:0}html,body{margin:0;padding:0;background:#fff}svg{display:block;width:72mm;height:auto}svg+svg{break-before:page}</style></head><body>${svg.replace(/<\?xml[^>]*\?>\s*/g, "").trim()}</body></html>`;

/** @param id Si son varios papeles, salen uno detrás de otro, cortados. */
export async function imprimirRollo(id: string | string[], que: "venta" | "cierre" = "venta"): Promise<void> {
  const papeles = [id].flat().map(async (x) => (await api.archivo(`/${que === "cierre" ? "cajas/cierres" : "facturas"}/${x}/rollo.svg`)).text());
  const svg = (await Promise.all(papeles)).join("");
  document.getElementById("rollo-impresion")?.remove();
  const marco = document.createElement("iframe");
  marco.id = "rollo-impresion";
  marco.title = "Impresión del ticket";
  // Lo que llega solo se dibuja: no puede ejecutar nada.
  marco.setAttribute("sandbox", "allow-same-origin allow-modals");
  // Fuera de la pantalla, pero con su tamaño: así se dibuja antes de imprimirse.
  marco.style.cssText = "position:fixed;left:-9999px;top:0;width:80mm;height:600px;border:0";
  marco.onload = () => {
    const doc = marco.contentDocument;
    const imprimir = () => {
      const donde = document.activeElement as HTMLElement | null;
      try {
        marco.contentWindow?.focus();
        marco.contentWindow?.print();
      } catch { /* el navegador no deja imprimir */ }
      // El cursor, donde estaba: el siguiente código que se lea tiene que ir al buscador.
      window.focus();
      donde?.focus();
    };
    // Con otra letra no cuadraría: se espera a que llegue la suya.
    const letras = doc?.fonts ? Promise.all([doc.fonts.load("400 10px Lato"), doc.fonts.load("700 10px Lato")]) : Promise.resolve();
    void letras.catch(() => undefined).then(() => setTimeout(imprimir, 50));
  };
  marco.srcdoc = paginaDeRollo(svg);
  document.body.appendChild(marco);
}
