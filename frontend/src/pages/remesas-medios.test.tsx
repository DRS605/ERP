import { describe, it, expect, vi, beforeEach } from "vitest";
import { render, screen, fireEvent, waitFor } from "@testing-library/react";
import { ProveedorToast } from "../lib/toast";

const { get, post } = vi.hoisted(() => ({ get: vi.fn(), post: vi.fn() }));
vi.mock("../lib/cliente", () => ({ api: { get, post, put: vi.fn(), del: vi.fn() } }));

import { RemesasPago } from "./RemesasPago";

// T7a: el medio de la forma de pago decide en qué fichero va cada pago.

const montar = () => render(<ProveedorToast><RemesasPago /></ProveedorToast>);

describe("Remesas de pago: el medio de cada factura", () => {
  beforeEach(() => {
    get.mockReset();
    post.mockReset();
    Object.defineProperty(URL, "createObjectURL", { value: vi.fn(() => "blob:x"), configurable: true });
    Object.defineProperty(URL, "revokeObjectURL", { value: vi.fn(), configurable: true });
  });

  it("cada gasto solo se puede elegir en el fichero de su medio", async () => {
    const BANCOS = [{ id: "b1", alias: "Cajamar", iban: "ES21 3058 0000 0000 0000 0001", banco: "Cajamar", predeterminada: true, activa: true }];
    const base = {
      proveedorId: "p1", proveedorNombre: "Envases SL", fechaGasto: "2026-11-01", numeroFacturaProveedor: null, vence: "2026-12-30", plazosPendientes: 1, totalPlazos: 1,
      vencido: false, pendiente: 121, iban: "ES91 2100 0418 4502 0005 1332", titular: null, bancoPagoId: null, bancoPago: null,
      pagable: true, motivo: null, transferible: true, motivoTransferencia: null, confirmable: true, motivoConfirming: null, medio: "NoIndicado", formaPago: null,
    };
    const PENDIENTES = [
      { ...base, gastoId: "g1", concepto: "Cajas", medio: "Confirming", formaPago: "Confirming 90", transferible: false, motivoTransferencia: "se le paga por confirming (forma de pago «Confirming 90»), no por transferencia." },
      { ...base, gastoId: "g2", concepto: "Film", medio: "Transferencia", formaPago: "Transferencia 30", confirmable: false, motivoConfirming: "se le paga por transferencia (forma de pago «Transferencia 30»), no por confirming." },
      { ...base, gastoId: "g3", concepto: "Alquiler", medio: "Domiciliacion", pagable: false, transferible: false, confirmable: false, motivo: "se paga por recibo domiciliado: lo carga el proveedor en la cuenta, no se le transfiere (forma de pago «Recibo 30»)." },
      { ...base, gastoId: "g4", concepto: "Palés", medio: "Pagare", pagable: false, confirmable: false, motivo: "se paga con pagaré, no desde un fichero bancario (forma de pago «Pagaré 60»)." },
    ];
    get.mockImplementation((r: string) =>
      Promise.resolve(r === "/tesoreria/cuentas-bancarias/opciones" ? BANCOS : r.startsWith("/tesoreria/pagos/pendientes") ? PENDIENTES : []),
    );
    post.mockResolvedValue({ fichero: "<xml/>", nombreArchivo: "confirming.txt", numeroRegistros: 3, total: 121, omitidos: [], ibanCargo: null });
    montar();
    await screen.findByText("Cajas");

    // Transferencias: solo «Film».
    expect(screen.queryByLabelText("Seleccionar Cajas")).toBeNull();
    expect(screen.getByText("Pago por confirming")).toHaveClass("warn");
    expect(screen.getByLabelText("Seleccionar Film")).toBeInTheDocument();
    expect(screen.getByText("Pago por recibo domiciliado")).toHaveAttribute("title", expect.stringContaining("lo carga el proveedor"));
    expect(screen.getByText("Pago por pagaré")).toBeInTheDocument();
    expect(screen.queryByLabelText("Seleccionar Alquiler")).toBeNull();
    expect(screen.queryByLabelText("Seleccionar Palés")).toBeNull();

    // Confirming: solo «Cajas».
    fireEvent.change(screen.getByLabelText("Formato"), { target: { value: "confirming" } });
    expect(screen.getByLabelText("Seleccionar Cajas")).toBeInTheDocument();
    expect(screen.queryByLabelText("Seleccionar Film")).toBeNull();
    expect(screen.getByText("Pago por transferencia")).toHaveClass("warn");
    fireEvent.click(screen.getByLabelText("Seleccionar todos"));
    fireEvent.click(screen.getByText("Generar fichero"));
    await waitFor(() => expect(post).toHaveBeenCalledWith("/tesoreria/confirming", expect.objectContaining({ gastoIds: ["g1"] })));
  });
});
