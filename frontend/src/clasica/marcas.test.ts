// Interfaz clásica: las listas de marcas y fabricantes abren su ficha de React y se escapan los nombres.
import { afterEach, beforeEach, expect, it } from "vitest";
import { cargarInterfazClasica, type InterfazClasica } from "../test/interfazClasica";

let ui: InterfazClasica;
const evaluar = <T,>(codigo: string) => (ui.win as unknown as { eval: (c: string) => T }).eval(codigo);
const filas = () => Array.from(ui.doc.querySelectorAll("table.lista-limpia tbody tr")).map((f) => Array.from(f.querySelectorAll("td")).map((c) => (c.textContent ?? "").replace(/\s+/g, " ").trim()));

beforeEach(() => {
  ui = cargarInterfazClasica();
  ui.iniciarSesion();
  ui.responder("/marcas", { cuerpo: [
    { id: "m1", nombre: "Coca-Cola", sinonimos: "Coca Cola", fabricanteId: "f1", fabricante: "Cobega", propia: false, activa: true, articulos: 2 },
    { id: "m2", nombre: "<b>Rara</b>", sinonimos: null, fabricanteId: null, fabricante: null, propia: true, activa: false, articulos: 0 },
  ] });
  ui.responder("/fabricantes", { cuerpo: [
    { id: "f1", nombre: "Cobega", marcas: ["Coca-Cola"], poblacion: null, pais: "ES", datosPendientes: ["dirección postal"], activo: true, articulos: 2 },
  ] });
});
afterEach(() => {
  expect(ui.errores).toEqual([]);
  ui.cerrar();
});

it("lista las marcas con su fabricante y su estado", async () => {
  evaluar('ir("cfg_marcas")');
  await ui.esperar();
  expect(filas()).toEqual([["Coca-Cola", "Coca Cola", "Cobega", "2", "Abrir"], ["<b>Rara</b> Propia De baja", "", "—", "—", "Abrir"]]);
});

it("lista los fabricantes con lo que les falta y abre su ficha", async () => {
  evaluar('ir("cfg_fabricantes")');
  await ui.esperar();
  expect(filas()).toEqual([["Cobega", "Coca-Cola", "", "ES", "dirección postal", "2", "Abrir"]]);
  evaluar('modalFabricante("f1")');
  await ui.esperar();
  const marco = ui.doc.querySelector("iframe.ficha-react");
  expect(marco?.getAttribute("src")).toContain("fabricante");
});
