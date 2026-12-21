// La interfaz clásica abre la ficha de artículo de React (alta, edición, copia y variantes) y solo ofrece en los
// documentos los artículos que se venden o se compran.
import { afterEach, beforeEach, describe, expect, it } from "vitest";
import { cargarInterfazClasica, type InterfazClasica } from "../test/interfazClasica";

const PRODUCTOS = [
  { id: "p1", nombre: "Libro técnico", referencia: "LIBRO", precioUnitario: 24, precioCompra: 13, codigoIva: "IVA4", tipo: "Bien", seVende: true, seCompra: true },
  { id: "p2", nombre: "Caja de cartón", referencia: "001", precioUnitario: 0, precioCompra: 1, codigoIva: "IVA21", tipo: "Bien", seVende: false, seCompra: true },
  { id: "p3", nombre: "Hora de consultoría", referencia: "CONS-H", precioUnitario: 60, precioCompra: 0, codigoIva: "IVA21", tipo: "Servicio", seVende: true, seCompra: false },
];

describe("Interfaz clásica: artículos", () => {
  let ui: InterfazClasica;
  const marco = () => ui.doc.querySelector("iframe.ficha-react") as HTMLIFrameElement | null;
  const direccion = () => marco()?.getAttribute("src");

  beforeEach(() => {
    ui = cargarInterfazClasica();
    ui.iniciarSesion();
    ui.responder("/productos", { cuerpo: PRODUCTOS });
    ui.responder("/clientes", { cuerpo: [{ id: "c1", nombre: "Mercados Levante" }] });
  });
  afterEach(() => {
    expect(ui.errores).toEqual([]);
    ui.cerrar();
  });

  it("alta, edición, variantes y duplicado abren la ficha React", () => {
    ui.win.modalProducto();
    expect(direccion()).toBe("/app/ficha/articulo/nuevo");
    expect(marco()?.title).toBe("Ficha del artículo");
    ui.win.modalProducto("p1");
    expect(direccion()).toBe("/app/ficha/articulo/p1");
    ui.win.modalProducto("p1", { pestana: "variantes" });
    expect(direccion()).toBe("/app/ficha/articulo/p1?pestana=variantes");
    ui.win.duplicarProducto("p1");
    expect(direccion()).toBe("/app/ficha/articulo/nuevo?copia=p1");
  });

  it("un pedido de compra solo ofrece lo que se compra, y lo que ya traiga la solicitud", async () => {
    const opciones = () => [...ui.doc.querySelectorAll("#ped_lineas .cmp-lped:first-child .lp-prod option")].map((o) => o.textContent);
    await ui.win.modalPedido();
    await ui.esperar();
    expect(opciones()).toEqual(["— Sin artículo —", "Libro técnico", "Caja de cartón"]);
    await ui.win.modalPedido("", [{ d: "Consultoría", c: 1, p: 60, prodId: "p3" }]);
    await ui.esperar();
    expect(opciones()).toContain("Hora de consultoría");
  });

  it("una factura solo ofrece lo que se vende", async () => {
    await ui.win.modalFactura();
    await ui.esperar();
    // El desplegable con búsqueda de las líneas se rellena de aquí.
    const ofrecidos = (ui.win as unknown as { eval: (c: string) => { l: string }[] }).eval("_comboData['prod']").map((o) => o.l);
    expect(ofrecidos).toEqual(["LIBRO · Libro técnico", "CONS-H · Hora de consultoría"]);
  });
});
