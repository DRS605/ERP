import { describe, it, expect, vi, beforeEach } from "vitest";
import { render, screen, fireEvent, waitFor } from "@testing-library/react";
import { ProveedorToast } from "../lib/toast";

const { get, post, put, del } = vi.hoisted(() => ({ get: vi.fn(), post: vi.fn(), put: vi.fn(), del: vi.fn() }));
vi.mock("../lib/cliente", () => ({ api: { get, post, put, del } }));

import { Personal } from "./Personal";
import { Aprobaciones } from "./Aprobaciones";
import { Inmovilizado } from "./Inmovilizado";

function montar(C: () => React.JSX.Element) {
  return render(<ProveedorToast><C /></ProveedorToast>);
}

describe("Inmovilizado, Personal y Aprobaciones", () => {
  beforeEach(() => { get.mockReset(); post.mockReset(); put.mockReset(); del.mockReset(); });

  it("Personal lista y crea una persona", async () => {
    get.mockImplementation((r: string) => Promise.resolve(r === "/personal" ? [{ id: "pe1", nombre: "Ana", puesto: "Oficial", tarifaHora: 25, activo: true }] : []));
    post.mockResolvedValue({ id: "pe2" });
    montar(Personal);
    expect(await screen.findByText("Ana")).toBeInTheDocument();
    fireEvent.click(screen.getByText("Nueva persona"));
    fireEvent.change(await screen.findByLabelText("Nombre"), { target: { value: "Luis" } });
    fireEvent.change(screen.getByLabelText("Tarifa/hora (€)"), { target: { value: "30" } });
    fireEvent.click(screen.getByText("Crear"));
    await waitFor(() => expect(post).toHaveBeenCalledWith("/personal", expect.objectContaining({ nombre: "Luis", tarifaHora: 30 })));
  });

  it("Aprobaciones lista solicitudes pendientes y aprueba una", async () => {
    get.mockImplementation((r: string) => {
      if (r === "/aprobaciones/reglas") return Promise.resolve([{ id: "rg1", tipoDocumento: "Factura", umbralImporte: 1000, activa: true }]);
      if (r.startsWith("/aprobaciones/solicitudes")) return Promise.resolve([{ id: "so1", tipoDocumento: "Factura", documentoId: "d1", referencia: "FA2026/5", importe: 1500, solicitanteUsuarioId: "u1", estado: "Pendiente", aprobadorUsuarioId: null, motivo: null, creadoEn: "2026-12-10T00:00:00Z", resueltaEn: null }]);
      return Promise.resolve([]);
    });
    post.mockResolvedValue({});
    montar(Aprobaciones);
    expect(await screen.findByText("FA2026/5")).toBeInTheDocument();
    fireEvent.click(screen.getByText("Aprobar"));
    await waitFor(() => expect(post).toHaveBeenCalledWith("/aprobaciones/solicitudes/so1/aprobar", undefined));
  });

  it("Inmovilizado lista y abre el cuadro de amortización", async () => {
    const INM = { id: "in1", codigo: "INM001", descripcion: "Furgoneta", cuentaActivo: "2170", cuentaAmortizacion: "2817", cuentaDotacion: "6817", fechaAdquisicion: "2026-01-01", fechaAlta: "2026-01-01", valorAdquisicion: 20000, valorResidual: 2000, periodicidad: "Anual", metodoContable: "Lineal", vidaUtilContable: 5, porcentajeDegresivoContable: 0, metodoFiscal: "Lineal", vidaUtilFiscal: 5, porcentajeDegresivoFiscal: 0, estado: "Activo", amortizacionAcumulada: 3600, valorNetoContable: 16400, fechaBaja: null, valorEnajenacion: null };
    get.mockImplementation((r: string) => {
      if (r === "/contabilidad/inmovilizado") return Promise.resolve([INM]);
      if (r === "/contabilidad/inmovilizado/in1/cuadro") return Promise.resolve({ codigo: "INM001", descripcion: "Furgoneta", baseAmortizable: 18000, amortizacionAcumulada: 3600, valorNetoContable: 16400, filas: [{ ejercicio: 2026, contable: 3600, fiscal: 3600, diferenciaTemporaria: 0, contabilizado: 3600 }] });
      return Promise.resolve([]);
    });
    montar(Inmovilizado);
    expect(await screen.findByText("Furgoneta")).toBeInTheDocument();
    fireEvent.click(screen.getByText("Furgoneta"));
    expect(await screen.findByText("Enajenar")).toBeInTheDocument();
    expect(screen.getByText("2026")).toBeInTheDocument();
  });
});
