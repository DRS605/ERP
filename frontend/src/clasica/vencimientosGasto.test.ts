// T6c2a en la interfaz clásica: el gasto dice cuándo vence (y en cuántos plazos), «Pagos» enseña el primer
// plazo pendiente de cada documento (lo pagado salda los primeros) y al editar un gasto se cambia su forma de pago.
import { afterEach, beforeEach, describe, expect, it } from "vitest";
import { cargarInterfazClasica, type InterfazClasica } from "../test/interfazClasica";

const FORMAS = [
  { id: "fp30", nombre: "Transferencia 30 días", activo: true },
  { id: "fp306090", nombre: "Recibo 30/60/90", activo: true },
  { id: "fpbaja", nombre: "Pagaré 120 (de baja)", activo: false },
];
const PLAZOS = [
  { numero: 1, fecha: "2026-03-31", importe: 100 },
  { numero: 2, fecha: "2026-04-30", importe: 100 },
  { numero: 3, fecha: "2099-05-30", importe: 100 },
];
const GASTO = {
  id: "g1", concepto: "Abono marzo", fecha: "2026-03-01", proveedorId: null, proveedorTexto: "Abonos del Sur SL", proveedorNif: "B12345674",
  baseImponible: 300, cuotaIva: 0, retencionIrpf: 0, porcentajeIrpf: 0, total: 300, estado: "Registrado", numeroFacturaProveedor: "A-1",
  formaPagoId: "fp306090", fechaVencimiento: "2099-05-30", vencimientos: PLAZOS,
};
const CONTADO = {
  ...GASTO, id: "g2", concepto: "Ticket gasoil", total: 50, baseImponible: 50, formaPagoId: null, fechaVencimiento: "2026-03-05",
  fecha: "2026-03-05", vencimientos: [{ numero: 1, fecha: "2026-03-05", importe: 50 }],
};

describe("Interfaz clásica: vencimientos de los gastos", () => {
  let ui: InterfazClasica;
  const vista = () => ui.doc.getElementById("view") as HTMLElement;
  const filaDe = (texto: string) => [...vista().querySelectorAll("tr")].find((tr) => tr.textContent?.includes(texto)) as HTMLTableRowElement;

  beforeEach(() => {
    ui = cargarInterfazClasica();
    ui.iniciarSesion();
    ui.responder("/proveedores", { cuerpo: [] });
    ui.responder("/impuestos/claves-retencion", { cuerpo: [] });
    ui.responder("/formas-pago", { cuerpo: FORMAS });
  });

  afterEach(() => {
    expect(ui.errores).toEqual([]);
    ui.cerrar();
  });

  it("la lista de gastos dice cuándo vence cada uno y cuántos plazos tiene", async () => {
    ui.responder("/gastos/buscar", { cuerpo: { elementos: [GASTO, CONTADO], total: 2, pagina: 1, totalPaginas: 1 } });
    ui.responder("/gastos", { cuerpo: [GASTO, CONTADO] });
    ui.win.ir("gastos");
    await ui.esperar();

    expect(filaDe("Abono marzo").textContent).toContain("31/03/2026");
    expect(filaDe("Abono marzo").textContent).toContain("3 plazos");
    expect(filaDe("Ticket gasoil").textContent).toContain("05/03/2026");
    expect(filaDe("Ticket gasoil").textContent).not.toContain("plazos");
  });

  it("«Pagos» enseña el primer plazo pendiente: lo pagado salda los primeros", async () => {
    ui.responder("/gastos", { cuerpo: [GASTO, CONTADO] });
    // Pagados 150: el plazo 1 está saldado y del 2 quedan 50 → vence el 30/04 (plazo 2/3).
    ui.responder("/gastos/g1/saldo", { cuerpo: { total: 300, liquidado: 150, pendiente: 150, estado: "Parcial" } });
    ui.responder("/gastos/g2/saldo", { cuerpo: { total: 50, liquidado: 50, pendiente: 0, estado: "Liquidado" } });
    ui.win.ir("pagos");
    await ui.esperar();

    const abono = filaDe("Abono marzo").textContent ?? "";
    expect(abono).toContain("30/04/2026");
    expect(abono).toContain("Plazo 2/3");
    // Un documento pagado conserva su vencimiento, sin plazo pendiente.
    const ticket = filaDe("Ticket gasoil").textContent ?? "";
    expect(ticket).toContain("05/03/2026");
    expect(ticket).not.toContain("Plazo");
  });

  it("«Editar gasto» enseña sus plazos y cambia la forma de pago", async () => {
    ui.responder("/gastos/g1", (p) => (p.metodo === "PUT" ? { cuerpo: GASTO } : { cuerpo: GASTO }));
    await ui.win.modalEditarGasto("g1");

    const forma = ui.doc.getElementById("eg_forma") as HTMLSelectElement;
    expect(forma.value).toBe("fp306090");
    expect([...forma.options].map((o) => o.textContent)).not.toContain("Pagaré 120 (de baja)");
    expect(ui.doc.getElementById("modalBody")?.textContent ?? ui.doc.body.textContent).toContain("3 plazos: 31/03/2026, 30/04/2026 y 30/05/2099");

    forma.value = "fp30";
    forma.dispatchEvent(new ui.win.Event("change", { bubbles: true }));
    (ui.doc.getElementById("modalOk") as HTMLButtonElement).click();
    await ui.esperar();

    const put = ui.peticiones.find((p) => p.metodo === "PUT" && p.url === "/gastos/g1");
    expect(put?.cuerpo).toMatchObject({ formaPagoId: "fp30", concepto: "Abono marzo" });
  });
});
