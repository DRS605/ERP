// B0-7 en la interfaz clásica: el recargo de equivalencia lo fija la ficha del cliente. En la factura,
// la casilla queda marcada y fija para un cliente en el régimen, y el total suma el recargo solo de
// los bienes con IVA.
import { afterEach, beforeEach, describe, expect, it } from "vitest";
import { cargarInterfazClasica, type InterfazClasica } from "../test/interfazClasica";

const CLIENTES = [
  { id: "c1", nombre: "Droguería Minorista", recargoEquivalencia: true },
  { id: "c2", nombre: "Empresa General SL", recargoEquivalencia: false },
];
const PRODUCTOS = [
  { id: "p1", nombre: "Detergente", precioUnitario: 100, codigoIva: "IVA21", tipo: "Bien" },
  { id: "p2", nombre: "Reparto", precioUnitario: 50, codigoIva: "IVA21", tipo: "Servicio" },
];

describe("Interfaz clásica: recargo de equivalencia desde la ficha del cliente", () => {
  let ui: InterfazClasica;
  const casilla = () => ui.doc.getElementById("f_recargo") as HTMLInputElement;
  const total = () => (ui.doc.getElementById("f_total") as HTMLElement).textContent ?? "";
  const elegirCliente = (id: string) => {
    (ui.doc.getElementById("f_cli") as HTMLInputElement).value = id;
    ui.win.facClientePick();
  };

  beforeEach(async () => {
    ui = cargarInterfazClasica();
    ui.iniciarSesion();
    ui.responder("/clientes", { cuerpo: CLIENTES });
    ui.responder("/productos", { cuerpo: PRODUCTOS });
    ui.responder("/facturas", (p) => (p.metodo === "POST" ? { estado: 201, cuerpo: { id: "f1", estado: "Emitida" } } : { cuerpo: [] }));
    await ui.win.modalFactura();
    await ui.esperar();
  });

  afterEach(() => {
    expect(ui.errores).toEqual([]);
    ui.cerrar();
  });

  it("con un cliente en recargo la casilla queda marcada y fija y el total lo suma", async () => {
    elegirCliente("c1");
    expect(casilla().checked).toBe(true);
    expect(casilla().disabled).toBe(true);

    await ui.win.facLineaProd(0, "p1");
    await ui.esperar();
    expect(total()).toContain("Recargo 5,20");
    expect(total()).toContain("Total 126,20");
  });

  it("un artículo de servicio no suma recargo", async () => {
    elegirCliente("c1");
    await ui.win.facLineaProd(0, "p1");
    await ui.win.facLineaProd(1, "p2");
    await ui.esperar();
    // 100 + 50 de base, 31,50 de IVA y solo 5,20 de recargo (el del detergente).
    expect(total()).toContain("Recargo 5,20");
    expect(total()).toContain("Total 186,70");
  });

  it("a un cliente sin recargo se le puede marcar a mano y se envía", async () => {
    elegirCliente("c2");
    expect(casilla().checked).toBe(false);
    expect(casilla().disabled).toBe(false);
    await ui.win.facLineaProd(0, "p1");
    await ui.esperar();
    expect(total()).not.toContain("Recargo");

    casilla().checked = true;
    casilla().dispatchEvent(new ui.win.Event("change", { bubbles: true }));
    expect(total()).toContain("Recargo 5,20");

    (ui.doc.getElementById("modalOk") as HTMLButtonElement).click();
    await ui.esperar();
    const post = ui.peticiones.find((p) => p.metodo === "POST" && p.url === "/facturas");
    expect(post?.cuerpo).toMatchObject({ clienteId: "c2", recargoEquivalencia: true });
  });
});

// El tipo del artículo decide si lleva recargo: la ficha clásica lo muestra y, al crear, propone «Bien»
// (antes guardaba siempre «Servicio» sin preguntar).
describe("Interfaz clásica: tipo del artículo", () => {
  let ui: InterfazClasica;
  const tipo = () => ui.doc.getElementById("p_tipo") as HTMLSelectElement;
  const cuerpo = (metodo: string, url: string) => ui.peticiones.find((p) => p.metodo === metodo && p.url === url)?.cuerpo as Record<string, unknown>;

  beforeEach(() => {
    ui = cargarInterfazClasica();
    ui.iniciarSesion();
    ui.responder("/productos", (p) => (p.metodo === "POST" ? { estado: 201, cuerpo: { id: "nuevo" } } : { cuerpo: [] }));
    ui.responder("/productos/p9", (p) => (p.metodo === "PUT" ? { cuerpo: { id: "p9" } } : { cuerpo: {} }));
  });

  afterEach(() => {
    expect(ui.errores).toEqual([]);
    ui.cerrar();
  });

  it("un artículo nuevo se propone como bien y se envía el tipo elegido", async () => {
    await ui.win.modalProducto();
    expect(tipo().value).toBe("Bien");
    (ui.doc.getElementById("p_nombre") as HTMLInputElement).value = "Caja de naranjas";
    (ui.doc.getElementById("modalOk") as HTMLButtonElement).click();
    await ui.esperar();
    expect(cuerpo("POST", "/productos")).toMatchObject({ nombre: "Caja de naranjas", tipo: "Bien" });
  });

  it("al editar un servicio conserva su tipo", async () => {
    await ui.win.modalProducto({ id: "p9", nombre: "Asesoría", tipo: "Servicio", precioUnitario: 60, codigoIva: "IVA21" });
    expect(tipo().value).toBe("Servicio");
    (ui.doc.getElementById("modalOk") as HTMLButtonElement).click();
    await ui.esperar();
    expect(cuerpo("PUT", "/productos/p9")).toMatchObject({ tipo: "Servicio" });
  });
});
