// T3b en la interfaz clásica: un cliente con régimen de IVA especial (intracomunitario, exportación,
// exento, ISP) factura sus líneas con IVA sin cuota; la factura lo avisa y los totales ya lo reflejan.
import { afterEach, beforeEach, describe, expect, it } from "vitest";
import { cargarInterfazClasica, type InterfazClasica } from "../test/interfazClasica";

const CLIENTES = [
  { id: "c1", nombre: "Vendite SRL", recargoEquivalencia: false, porcentajeIrpfDefecto: 0, portes: "NoAplica", descuentoProntoPago: 0, regimenIva: "Intracomunitario" },
  { id: "c2", nombre: "Bar La Plaza", recargoEquivalencia: true, porcentajeIrpfDefecto: 0, portes: "NoAplica", descuentoProntoPago: 0, regimenIva: "General" },
  { id: "c3", nombre: "Tienda Canarias SL", recargoEquivalencia: true, porcentajeIrpfDefecto: 0, portes: "NoAplica", descuentoProntoPago: 0, regimenIva: "Exportacion" },
];

describe("Interfaz clásica: régimen de IVA del cliente en la factura", () => {
  let ui: InterfazClasica;
  const elegirCliente = (id: string) => {
    (ui.doc.getElementById("f_cli") as HTMLInputElement).value = id;
    ui.win.facClientePick();
  };
  const total = () => ui.doc.getElementById("f_total")!.textContent ?? "";

  beforeEach(async () => {
    ui = cargarInterfazClasica();
    ui.iniciarSesion();
    ui.responder("/clientes", { cuerpo: CLIENTES });
    ui.responder("/productos", { cuerpo: [{ id: "p1", nombre: "Tomate", precioUnitario: 100, codigoIva: "IVA10", tipo: "Producto" }] });
    ui.responder("/facturas", (p) => (p.metodo === "POST" ? { estado: 201, cuerpo: { id: "f1", estado: "Emitida" } } : { cuerpo: [] }));
    await ui.win.modalFactura();
    await ui.esperar();
    await ui.win.facLineaProd(0, "p1");
    await ui.esperar();
  });

  afterEach(() => {
    expect(ui.errores).toEqual([]);
    ui.cerrar();
  });

  it("un cliente intracomunitario va sin IVA y se avisa en la cabecera", () => {
    elegirCliente("c1");
    expect(ui.doc.getElementById("f_cli_resumen")!.textContent).toContain("IVA según su régimen: entrega intracomunitaria exenta");
    expect(total()).toContain("IVA 0,00");
    expect(total()).toContain("Total 100,00");
    expect(ui.doc.getElementById("f_totales")!.textContent).toContain("Base entrega intracomunitaria exenta");
  });

  it("el régimen general mantiene el IVA del artículo y el recargo de la ficha", () => {
    elegirCliente("c2");
    expect(ui.doc.getElementById("f_cli_resumen")!.textContent).not.toContain("régimen");
    expect(total()).toContain("IVA 10,00");
    expect(total()).toContain("Recargo 1,40");
  });

  it("la exportación anula también el recargo aunque la ficha lo tenga", () => {
    elegirCliente("c3");
    expect(total()).toContain("IVA 0,00");
    expect(total()).not.toContain("Recargo");
  });
});
