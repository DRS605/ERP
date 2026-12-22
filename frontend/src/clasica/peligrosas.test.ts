// Interfaz clásica: la lista de mercancías peligrosas en uso abre su ficha de React y se escapan los textos.
import { afterEach, beforeEach, expect, it } from "vitest";
import { cargarInterfazClasica, type InterfazClasica } from "../test/interfazClasica";

let ui: InterfazClasica;
const evaluar = <T,>(codigo: string) => (ui.win as unknown as { eval: (c: string) => T }).eval(codigo);
const filas = () => Array.from(ui.doc.querySelectorAll("table.lista-limpia tbody tr")).map((f) => Array.from(f.querySelectorAll("td")).map((c) => (c.textContent ?? "").replace(/\s+/g, " ").trim()));

beforeEach(() => {
  ui = cargarInterfazClasica();
  ui.iniciarSesion();
  ui.responder("/mercancias-peligrosas", { cuerpo: { enMaestro: 2900, total: 2, mercancias: [
    { id: "m1", numeroOnu: "1263", designacion: "PINTURA <laca>", clase: "3", grupoEmbalaje: "II", categoriaTransporte: 2, codigoTunel: "D/E", activa: true, articulos: 3 },
    { id: "m2", numeroOnu: "0004", designacion: "PICRATO AMÓNICO", clase: "1", grupoEmbalaje: null, categoriaTransporte: 0, codigoTunel: null, activa: false, articulos: 1 },
  ] } });
});
afterEach(() => {
  expect(ui.errores).toEqual([]);
  ui.cerrar();
});

it("lista las que se usan y abre su ficha", async () => {
  evaluar('ir("cfg_peligrosas")');
  await ui.esperar();
  expect(filas()).toEqual([["UN 1263", "PINTURA <laca>", "3", "II", "2", "D/E", "3", "Abrir"], ["UN 0004 De baja", "PICRATO AMÓNICO", "1", "—", "0", "—", "1", "Abrir"]]);
  evaluar('modalPeligrosa("m1")');
  await ui.esperar();
  expect(ui.doc.querySelector("iframe.ficha-react")?.getAttribute("src")).toContain("/ficha/peligrosa/m1");
});
