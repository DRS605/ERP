import { describe, it, expect, vi, beforeEach } from "vitest";
import { render, screen, fireEvent, waitFor, within } from "@testing-library/react";
import { ProveedorToast } from "../lib/toast";

const { get, post, put, del } = vi.hoisted(() => ({ get: vi.fn(), post: vi.fn(), put: vi.fn(), del: vi.fn() }));
vi.mock("../lib/cliente", () => ({ api: { get, post, put, del } }));

import { Gastos } from "./Gastos";

// T6c2a: la forma de pago del gasto y sus vencimientos (plazos de pago).

const FORMAS = [
  { id: "fp30", nombre: "Transferencia 30 días", activo: true, generaVencimiento: true, resumenPlazos: "30" },
  { id: "fp306090", nombre: "Recibo 30/60/90", activo: true, generaVencimiento: true, resumenPlazos: "30/60/90" },
  { id: "fpvieja", nombre: "Pagaré 120 (de baja)", activo: false, generaVencimiento: true, resumenPlazos: "120" },
];
const PROVEEDORES = [
  { id: "pr1", nombre: "Abonos del Sur SL", nifFiscal: "B12345674", porcentajeIrpfDefecto: 0, claveRetencion: null, formaPagoDefectoId: "fp30" },
  { id: "pr2", nombre: "Sin forma SL", nifFiscal: null, porcentajeIrpfDefecto: 0, claveRetencion: null, formaPagoDefectoId: null },
];
const GASTO = {
  id: "g1", proveedorId: "pr1", proveedorTexto: "Abonos del Sur SL", concepto: "Abono marzo", fecha: "2026-03-01",
  baseImponible: 300, codigoIva: "IVA0", porcentajeIva: 0, cuotaIva: 0, porcentajeIrpf: 0, retencionIrpf: 0, total: 300,
  estado: "Registrado", numeroFacturaProveedor: "A-1", proveedorNif: "B12345674", claveRetencion: null,
  formaPagoId: "fp306090", fechaVencimiento: "2026-05-30",
  vencimientos: [
    { numero: 1, fecha: "2026-03-31", importe: 100 },
    { numero: 2, fecha: "2026-04-30", importe: 100 },
    { numero: 3, fecha: "2026-05-30", importe: 100 },
  ],
};

function resp(extra: Record<string, unknown> = {}) {
  return (ruta: string) => {
    const datos: Record<string, unknown> = {
      "/proveedores": PROVEEDORES,
      "/formas-pago?uso=pagos": FORMAS,
      "/impuestos": [{ codigo: "IVA21", nombre: "IVA general", porcentaje: 21 }, { codigo: "IVA0", nombre: "Exento", porcentaje: 0 }],
      ...extra,
    };
    return ruta in datos ? Promise.resolve(datos[ruta]) : Promise.reject(new Error("404"));
  };
}
const montar = () => render(<ProveedorToast><Gastos /></ProveedorToast>);
const cambiar = (etiqueta: string, valor: string) => fireEvent.change(screen.getByLabelText(etiqueta), { target: { value: valor } });
const opciones = (etiqueta: string) => within(screen.getByLabelText(etiqueta)).getAllByRole("option").map((o) => o.textContent);

describe("Gastos: forma de pago y vencimientos", () => {
  beforeEach(() => { get.mockReset(); post.mockReset(); put.mockReset(); });

  it("la lista dice cuándo vence cada gasto y cuántos plazos tiene", async () => {
    get.mockImplementation(resp({ "/gastos": [GASTO] }));
    montar();
    expect(await screen.findByText("31/03/2026")).toBeInTheDocument();
    expect(screen.getByText("3 plazos")).toBeInTheDocument();
  });

  it("el detalle muestra la forma de pago y los plazos con su importe", async () => {
    get.mockImplementation(resp({ "/gastos": [GASTO] }));
    montar();
    fireEvent.click(await screen.findByText("Abono marzo"));
    await waitFor(() => expect(screen.getByText("Recibo 30/60/90")).toBeInTheDocument());
    const plazos = screen.getAllByText(/^Plazo \d$/).map((c) => c.closest("tr")!.textContent);
    expect(plazos).toEqual([
      expect.stringMatching(/Plazo 1.*31\/03\/2026.*100,00/),
      expect.stringMatching(/Plazo 2.*30\/04\/2026.*100,00/),
      expect.stringMatching(/Plazo 3.*30\/05\/2026.*100,00/),
    ]);
  });

  it("un gasto al contado muestra un único vencimiento en su fecha", async () => {
    const contado = { ...GASTO, id: "g2", concepto: "Ticket", formaPagoId: null, fechaVencimiento: "2026-03-01", vencimientos: [{ numero: 1, fecha: "2026-03-01", importe: 300 }] };
    get.mockImplementation(resp({ "/gastos": [contado] }));
    montar();
    fireEvent.click(await screen.findByText("Ticket"));
    expect(await screen.findByText("Al contado")).toBeInTheDocument();
    expect(screen.getByText("Vence", { selector: "td" }).closest("tr")!.textContent).toMatch(/01\/03\/2026.*300,00/);
  });

  it("al registrar, la forma vacía dice cómo vencerá según el proveedor y sus condiciones en la empresa", async () => {
    get.mockImplementation(resp({ "/gastos": [], "/proveedores/pr1/condiciones": { formaPagoId: null, diasVencimiento: 0, diasPago: [5, 20] } }));
    post.mockResolvedValue({});
    montar();
    fireEvent.click(await screen.findByText("+ Nuevo gasto"));
    expect(opciones("Forma de pago")[0]).toBe("Al contado");
    // Solo las formas activas se ofrecen.
    expect(opciones("Forma de pago")).not.toContain("Pagaré 120 (de baja)");

    cambiar("Proveedor", "pr1");
    await waitFor(() => expect(opciones("Forma de pago")[0]).toBe("La del proveedor (Transferencia 30 días, días de pago 5 y 20)"));

    cambiar("Concepto", "Abono abril");
    cambiar("Base (€)", "100");
    fireEvent.click(screen.getByText("Registrar gasto"));
    await waitFor(() => expect(post).toHaveBeenCalledWith("/gastos", expect.objectContaining({ proveedorId: "pr1", formaPagoId: null })));
  });

  it("la forma de las condiciones en la empresa manda sobre la habitual del proveedor", async () => {
    get.mockImplementation(resp({ "/gastos": [], "/proveedores/pr2/condiciones": { formaPagoId: "fp306090", diasVencimiento: 0, diasPago: [] } }));
    montar();
    fireEvent.click(await screen.findByText("+ Nuevo gasto"));
    cambiar("Proveedor", "pr2");
    await waitFor(() => expect(opciones("Forma de pago")[0]).toBe("La del proveedor (Recibo 30/60/90)"));
  });

  it("sin forma, las condiciones con días dicen a cuántos días vence", async () => {
    get.mockImplementation(resp({ "/gastos": [], "/proveedores/pr2/condiciones": { formaPagoId: null, diasVencimiento: 45, diasPago: [] } }));
    montar();
    fireEvent.click(await screen.findByText("+ Nuevo gasto"));
    cambiar("Proveedor", "pr2");
    await waitFor(() => expect(opciones("Forma de pago")[0]).toBe("La del proveedor (A 45 días)"));
  });

  it("se puede elegir otra forma de pago al registrar", async () => {
    get.mockImplementation(resp({ "/gastos": [] }));
    post.mockResolvedValue({});
    montar();
    fireEvent.click(await screen.findByText("+ Nuevo gasto"));
    cambiar("Concepto", "Gasoil");
    cambiar("Base (€)", "50");
    cambiar("Forma de pago", "fp306090");
    fireEvent.click(screen.getByText("Registrar gasto"));
    await waitFor(() => expect(post).toHaveBeenCalledWith("/gastos", expect.objectContaining({ formaPagoId: "fp306090" })));
  });

  it("al editar se cambia la forma de pago y se avisa de que se recalculan los plazos", async () => {
    get.mockImplementation(resp({ "/gastos": [GASTO] }));
    put.mockResolvedValue({ ...GASTO, formaPagoId: "fp30" });
    montar();
    fireEvent.click(await screen.findByText("Abono marzo"));
    fireEvent.click(await screen.findByText("Editar"));
    expect((screen.getByLabelText("Forma de pago") as HTMLSelectElement).value).toBe("fp306090");
    expect(screen.getByText("Al cambiar la fecha o la forma de pago se recalculan los plazos.")).toBeInTheDocument();
    cambiar("Forma de pago", "fp30");
    fireEvent.click(screen.getByText("Guardar"));
    await waitFor(() => expect(put).toHaveBeenCalledWith("/gastos/g1", expect.objectContaining({ formaPagoId: "fp30" })));
  });
});
