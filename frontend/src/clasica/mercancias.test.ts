// Interfaz clásica: la lista de códigos de mercancía en uso abre su ficha de React y se escapan los textos.
import { afterEach, beforeEach, expect, it } from "vitest";
import { cargarInterfazClasica, type InterfazClasica } from "../test/interfazClasica";

let ui: InterfazClasica;
const evaluar = <T,>(codigo: string) => (ui.win as unknown as { eval: (c: string) => T }).eval(codigo);
const filas = () => Array.from(ui.doc.querySelectorAll("table.lista-limpia tbody tr")).map((f) => Array.from(f.querySelectorAll("td")).map((c) => (c.textContent ?? "").replace(/\s+/g, " ").trim()));

beforeEach(() => {
  ui = cargarInterfazClasica();
  ui.iniciarSesion();
  ui.responder("/codigos-mercancia", { cuerpo: { enMaestro: 900, total: 2, codigos: [
    { id: "c1", codigo: "22042138", descripcion: "Vino <2 l>", unidadSuplementaria: "l", caducado: false, familias: 1, articulos: 2 },
    { id: "c2", codigo: "4901990010", descripcion: null, unidadSuplementaria: null, caducado: true, familias: 0, articulos: 1 },
  ] } });
});
afterEach(() => {
  expect(ui.errores).toEqual([]);
  ui.cerrar();
});

it("lista los que se usan y abre su ficha", async () => {
  evaluar('ir("cfg_mercancias")');
  await ui.esperar();
  expect(filas()).toEqual([["2204 21 38", "Vino <2 l>", "l", "1", "2", "Abrir"], ["4901 99 00 10 Caducado", "—", "—", "—", "1", "Abrir"]]);
  evaluar('modalMercancia("c1")');
  await ui.esperar();
  expect(ui.doc.querySelector("iframe.ficha-react")?.getAttribute("src")).toContain("/ficha/mercancia/c1");
});
