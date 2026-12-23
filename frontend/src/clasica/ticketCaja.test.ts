// El ticket que la caja manda directo a la impresora, sin pasar por su PDF: con su QR tributario, y con el impuesto por su nombre.
import { afterEach, beforeEach, describe, expect, it } from "vitest";
import { cargarInterfazClasica, type InterfazClasica } from "../test/interfazClasica";

const TICKET = {
  id: "t1", numeroCompleto: "T2026/000001", fechaEmision: "2026-12-23", clienteId: null, baseImponible: 10, cuotaIva: 2.1, recargoTotal: 0, total: 12.1,
  lineas: [{ descripcion: "Café", cantidad: 1, precioUnitario: 10, porcentajeIva: 21, base: 10, cuotaIva: 2.1, codigoIva: "IVA21" }],
};

describe("Interfaz clásica: el ticket de la caja", () => {
  let ui: InterfazClasica;
  let ticket: object;
  let qr: { estado?: number; cuerpo: unknown; tipo?: string };
  const impreso = async () => {
    await ui.win.imprimirTicket("t1");
    await ui.esperar();
    return new DOMParser().parseFromString((ui.doc.getElementById("ticketPrint") as HTMLIFrameElement).srcdoc, "text/html").body;
  };

  beforeEach(() => {
    ui = cargarInterfazClasica();
    ui.iniciarSesion();
    ticket = TICKET;
    ui.responder("/facturas/t1", () => ({ cuerpo: ticket }));
    ui.responder("/facturas/t1/qr", () => qr);
    ui.responder("/empresas/actual", { cuerpo: { razonSocial: "Tienda SL", nif: "B12345674" } });
  });
  afterEach(() => ui.cerrar());

  it("empieza por el QR tributario con su rótulo y su leyenda", async () => {
    qr = { cuerpo: { imagen: "QUJD", encima: "QR tributario:", destacado: "VERI*FACTU", debajo: "Factura verificable en la sede electrónica de la AEAT" } };
    const papel = await impreso();
    expect(papel.textContent!.trim().startsWith("QR tributario:")).toBe(true);
    expect(papel.querySelector("img")!.getAttribute("src")).toBe("data:image/png;base64,QUJD");
    expect(papel.querySelector("img")!.style.width).toBe("32mm");
    expect(papel.textContent).toContain("VERI*FACTU");
    expect(papel.textContent).toContain("Factura verificable en la sede electrónica de la AEAT");
    expect(papel.textContent).toContain("Cuota IVA");
    expect(ui.errores).toEqual([]);
  });

  it("sin la leyenda si la empresa no envía a la AEAT, y sin código si está en el SII", async () => {
    qr = { cuerpo: { imagen: "QUJD", encima: "QR tributario:", destacado: null, debajo: null } };
    expect((await impreso()).textContent).not.toContain("VERI*FACTU");
    qr = { estado: 204, cuerpo: "", tipo: "" };
    const papel = await impreso();
    expect(papel.querySelector("img")).toBeNull();
    expect(papel.textContent).not.toContain("QR tributario");
  });

  it("si el código no llega, avisa y no imprime un ticket sin él", async () => {
    qr = { estado: 500, cuerpo: { title: "No se pudo hacer el código." } };
    await ui.win.imprimirTicket("t1");
    await ui.esperar();
    expect(ui.doc.getElementById("ticketPrint")).toBeNull();
    expect(ui.doc.getElementById("toast")!.textContent).toBe("No se pudo hacer el código.");
  });

  it("en Canarias el impuesto se llama IGIC", async () => {
    ticket = { ...TICKET, lineas: [{ ...TICKET.lineas[0], codigoIva: "IGIC7", porcentajeIva: 7 }] };
    qr = { estado: 204, cuerpo: "", tipo: "" };
    const papel = await impreso();
    expect(papel.textContent).toContain("Cuota IGIC");
    expect(papel.textContent).toContain("IGIC incluido");
  });
});
