import { describe, it, expect, vi, beforeEach } from "vitest";
import { render, screen, fireEvent, waitFor } from "@testing-library/react";
import { ProveedorToast } from "../lib/toast";

const { get, post, del } = vi.hoisted(() => ({ get: vi.fn(), post: vi.fn(), del: vi.fn() }));
vi.mock("../lib/cliente", () => ({ api: { get, post, put: vi.fn(), del } }));

import { Financiacion } from "./Financiacion";
import { PrevisionTesoreria } from "./PrevisionTesoreria";
import { Conciliacion } from "./Conciliacion";

function montar(C: () => React.JSX.Element) {
  return render(<ProveedorToast><C /></ProveedorToast>);
}

describe("Tesorería (2): financiación, previsión y conciliación", () => {
  beforeEach(() => { get.mockReset(); post.mockReset(); del.mockReset(); });

  it("Financiación muestra el cuadro de amortización y paga la siguiente cuota", async () => {
    const FIN = [{ id: "fin1", tipo: "Prestamo", descripcion: "Préstamo coche", entidad: "BBVA", capital: 10000, tipoInteresAnual: 5, numeroCuotas: 12, periodicidadMeses: 1, valorResidual: 0, cuotasPagadas: 2, estado: "Vigente", cuotaPeriodica: 856, pendienteActual: 8000, proximaCuota: "2026-12-20" }];
    const CUADRO = [
      { numero: 1, fecha: "2026-01-20", cuota: 856, interes: 41, amortizacion: 815, pendiente: 9185, pagada: true },
      { numero: 3, fecha: "2026-03-20", cuota: 856, interes: 34, amortizacion: 822, pendiente: 7500, pagada: false },
    ];
    get.mockImplementation((r: string) => Promise.resolve(r === "/financiacion" ? FIN : r === "/financiacion/fin1/cuadro" ? CUADRO : []));
    post.mockResolvedValue(FIN[0]);
    montar(Financiacion);
    expect(await screen.findByText("Préstamo coche")).toBeInTheDocument();
    fireEvent.click(screen.getByText("Préstamo coche"));
    const pagar = await screen.findByText("Pagar siguiente");
    fireEvent.click(pagar);
    await waitFor(() => expect(post).toHaveBeenCalledWith("/financiacion/fin1/cuota", { deshacer: false }));
  });

  it("Previsión proyecta el saldo y añade una previsión manual", async () => {
    const PROY = {
      hoy: "2026-12-16", saldoInicial: 5000, semanas: 12, saldoFinal: 7200, saldoMinimo: 4800, fechaSaldoMinimo: "2026-12-30", granularidad: "Semanal",
      tramos: [{ etiqueta: "Semana del 16/12", desde: "2026-12-16", hasta: "2026-12-22", vencido: false, entradas: 1210, salidas: 300, neto: 910, saldoProyectado: 5910 }],
    };
    get.mockImplementation((r: string) => Promise.resolve(r.startsWith("/tesoreria/proyeccion") ? PROY : []));
    post.mockResolvedValue({ id: "p1" });
    montar(PrevisionTesoreria);
    expect(await screen.findByText("Saldo final previsto")).toBeInTheDocument();
    expect(screen.getByText("Semana del 16/12")).toBeInTheDocument();
    fireEvent.click(screen.getByText("Añadir previsión"));
    fireEvent.change(await screen.findByLabelText("Concepto"), { target: { value: "Subvención" } });
    fireEvent.change(screen.getByLabelText("Importe (€)"), { target: { value: "2000" } });
    fireEvent.click(screen.getByText("Añadir"));
    await waitFor(() => expect(post).toHaveBeenCalledWith("/tesoreria/previsiones", expect.objectContaining({ concepto: "Subvención", importe: 2000 })));
  });

  it("Conciliación analiza el extracto y casa un apunte con su factura", async () => {
    post.mockImplementation((r: string) => {
      if (r === "/tesoreria/conciliacion") return Promise.resolve({ cuenta: "ES12", desde: null, hasta: null, saldoInicial: null, saldoFinal: 1210, apuntes: [{ fecha: "2026-12-10", importe: 1210, concepto: "TRANSF ACME", sugerencia: { tipo: "Cobro", documentoId: "f1", documento: "FA2026/000001", pendiente: 1210 } }] });
      return Promise.resolve({});
    });
    montar(Conciliacion);
    fireEvent.change(screen.getByLabelText(/Extracto bancario/), { target: { value: "contenido n43" } });
    fireEvent.click(screen.getByText("Analizar extracto"));
    expect(await screen.findByText("FA2026/000001")).toBeInTheDocument();
    expect(screen.getByText(/Cobro de/)).toBeInTheDocument();
    fireEvent.click(screen.getByText("Casar"));
    await waitFor(() => expect(post).toHaveBeenCalledWith("/cobros", expect.objectContaining({ facturaId: "f1", importe: 1210 })));
    expect(post).not.toHaveBeenCalledWith("/pagos", expect.anything());
    expect(await screen.findByText("Casado")).toBeInTheDocument();
  });

  it("Conciliación casa un cargo con su gasto como pago, por el importe en positivo", async () => {
    post.mockImplementation((r: string) => {
      if (r === "/tesoreria/conciliacion") return Promise.resolve({ cuenta: "ES12", desde: null, hasta: null, saldoInicial: null, saldoFinal: 0, apuntes: [{ fecha: "2026-12-11", importe: -363, concepto: "RECIBO SUMINISTROS", sugerencia: { tipo: "Pago", documentoId: "g1", documento: "Suministros SA · F-88", pendiente: 363 } }] });
      return Promise.resolve({});
    });
    montar(Conciliacion);
    fireEvent.change(screen.getByLabelText(/Extracto bancario/), { target: { value: "contenido n43" } });
    fireEvent.click(screen.getByText("Analizar extracto"));
    expect(await screen.findByText("Suministros SA · F-88")).toBeInTheDocument();
    expect(screen.getByText(/Pago de/)).toBeInTheDocument();
    fireEvent.click(screen.getByText("Casar"));
    await waitFor(() => expect(post).toHaveBeenCalledWith("/pagos", expect.objectContaining({ gastoId: "g1", importe: 363 })));
    expect(post).not.toHaveBeenCalledWith("/cobros", expect.anything());
  });

  it("Conciliación apunta la devolución de lo que un cliente tenía a favor", async () => {
    post.mockImplementation((r: string) => {
      if (r === "/tesoreria/conciliacion") return Promise.resolve({ cuenta: "ES12", desde: null, hasta: null, saldoInicial: null, saldoFinal: 0, apuntes: [{ fecha: "2026-12-11", importe: -48.4, concepto: "ABONO CLIENTE", sugerencia: { tipo: "Devolucion", documentoId: "f9", documento: "RE2026/000001 · ACME", pendiente: 48.4 } }] });
      return Promise.resolve({});
    });
    montar(Conciliacion);
    fireEvent.change(screen.getByLabelText(/Extracto bancario/), { target: { value: "contenido n43" } });
    fireEvent.click(screen.getByText("Analizar extracto"));
    expect((await screen.findByText("RE2026/000001 · ACME")).parentElement).toHaveTextContent("Devolución al cliente de");
    fireEvent.click(screen.getByText("Casar"));
    await waitFor(() => expect(post).toHaveBeenCalledWith("/facturas/f9/devolver", { importe: 48.4, fecha: "2026-12-11", metodo: "Transferencia" }));
  });
});
