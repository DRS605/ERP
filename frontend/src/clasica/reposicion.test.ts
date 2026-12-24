// Interfaz clásica: los pedidos de compra con sus botones y, encima, lo que hay que reponer.
import { afterEach, beforeEach, describe, expect, it } from "vitest";
import { reposicion } from "../lib/reposicion.fixture";
import { cargarInterfazClasica, type InterfazClasica } from "../test/interfazClasica";

const pedido = (id: string, estado: string, mas: object = {}) => ({
  id, numeroCompleto: id, proveedorTexto: "Papelería Turia", fecha: "2026-12-10", total: 100, estado, recibidoCompleto: false, hayQueFacturar: false,
  lineas: [{ id: "l1", descripcion: "Papel", cantidad: 10, cantidadRecibida: 0 }], ...mas,
});

let ui: InterfazClasica;
const texto = () => (ui.doc.querySelector("#view")?.textContent ?? ui.doc.body.textContent ?? "").replace(/\s+/g, " ");
const botones = () => [...ui.doc.querySelectorAll("button")].map((b) => (b.textContent ?? "").trim());

beforeEach(() => {
  ui = cargarInterfazClasica();
  ui.iniciarSesion();
});
afterEach(() => {
  expect(ui.errores).toEqual([]);
  ui.cerrar();
});

describe("Interfaz clásica: pedidos de compra y reposición", () => {
  it("cada pedido lleva los botones de su estado", async () => {
    ui.responder("/compras/pedidos", { cuerpo: [pedido("7", "Borrador"), pedido("8", "Recibido", { hayQueFacturar: true, lineas: [{ id: "l1", cantidad: 10, cantidadRecibida: 4 }] })] });
    ui.responder("/compras/reposicion", { cuerpo: [] });
    await ui.win.vPedidos();
    await ui.esperar();
    expect(botones()).toEqual(expect.arrayContaining(["Confirmar", "Recibir", "Facturar recepciones"]));
    expect(texto()).not.toContain("Reposición");
  });

  it("dice lo que falta, de dónde sale, y solo pide lo que se compra y no está en un borrador", async () => {
    ui.responder("/compras/pedidos", { cuerpo: [] });
    ui.responder("/compras/reposicion", { cuerpo: [
      reposicion({ productoId: "p1", nombre: "Papel A4", unidad: "paquete", cantidad: 90, proveedorId: "v1", proveedorNombre: "Papelería Turia", unidadCompra: "caja", cantidadCompra: 18, precioUnidadCompra: 15.5 }),
      reposicion({ productoId: "p2", nombre: "Tinta", cantidad: 5, enBorrador: 5, proveedorId: "v1", proveedorNombre: "Papelería Turia", cantidadCompra: 5 }),
      reposicion({ productoId: "p3", nombre: "Zumo", almacenId: "t", almacenNombre: "Tienda", cantidad: 42, reponer: "Traspaso", almacenOrigenId: "g", cantidadTraspaso: 40, otrosAlmacenes: [{ almacenId: "g", nombre: "General", libre: 40 }] }),
    ] });
    await ui.win.vPedidos();
    await ui.esperar();
    expect(texto()).toMatch(/Papelería Turia: 18 caja a 15,50/);
    expect(texto()).toContain("5 en pedidos en borrador");
    expect(texto()).toContain("En Tienda");
    expect(texto()).toContain("Traspaso desde General: 40");
    expect(botones()).toContain("Pedir un artículo");
    expect(botones().filter((b) => b === "Pedir")).toHaveLength(2);
  });
});
