import { describe, it, expect, vi, beforeEach } from "vitest";
import { render, screen, fireEvent, waitFor } from "@testing-library/react";
import { ProveedorToast } from "../lib/toast";

const { get, post, del } = vi.hoisted(() => ({ get: vi.fn(), post: vi.fn(), del: vi.fn() }));
vi.mock("../lib/cliente", () => ({ api: { get, post, put: vi.fn(), del } }));

import { Financiacion } from "./Financiacion";
import { PrevisionTesoreria } from "./PrevisionTesoreria";
import { Conciliacion } from "./Conciliacion";
import { RemesasPago } from "./RemesasPago";

function montar(C: () => React.JSX.Element) {
  return render(<ProveedorToast><C /></ProveedorToast>);
}

describe("Tesorería (2): pagos, financiación, previsión, conciliación, remesas", () => {
  beforeEach(() => { get.mockReset(); post.mockReset(); del.mockReset(); });

  it("La remesa de pagos lista los gastos pagables con la cuenta del proveedor y paga desde el banco de cargo elegido", async () => {
    const BANCOS = [
      { id: "b1", alias: "Cajamar", iban: "ES21 3058 0000 0000 0000 0001", banco: "Cajamar", predeterminada: true, activa: true },
      { id: "b2", alias: "Santander", iban: "ES68 0049 0000 0000 0000 0002", banco: "Santander", predeterminada: false, activa: true },
    ];
    const base = { proveedorId: "p1", fechaGasto: "2026-11-01", titular: null, bancoPagoId: null, bancoPago: null, pagable: true, motivo: null, transferible: true, motivoTransferencia: null };
    const PENDIENTES = [
      { ...base, gastoId: "g1", concepto: "Factura luz", numeroFacturaProveedor: "E-55", proveedorNombre: "Endesa", vence: "2026-12-01", plazosPendientes: 2, totalPlazos: 2, vencido: true, pendiente: 121, iban: "ES91 2100 0418 4502 0005 1332" },
      { ...base, gastoId: "g2", concepto: "Gasoil", numeroFacturaProveedor: null, proveedorId: "p2", proveedorNombre: "Repsol", vence: "2026-12-25", plazosPendientes: 1, totalPlazos: 1, vencido: false, pendiente: 60, iban: null, transferible: false, motivoTransferencia: "Repsol no tiene una cuenta bancaria para pagarle." },
      { ...base, gastoId: "g3", concepto: "Seguro", numeroFacturaProveedor: null, proveedorId: "p3", proveedorNombre: "Mapfre", vence: "2026-12-28", plazosPendientes: 1, totalPlazos: 1, vencido: false, pendiente: 300, iban: "ES79 2100 0813 6101 2345 6789", bancoPagoId: "b2", bancoPago: "Santander", pagable: false, motivo: "Mapfre: se le paga desde Santander (ES68 …): va en una remesa de esa cuenta." },
      { ...base, gastoId: "g4", concepto: "Alquiler", numeroFacturaProveedor: null, proveedorId: "p4", proveedorNombre: "Inmo", vence: "2026-12-30", plazosPendientes: 1, totalPlazos: 1, vencido: false, pendiente: 500, iban: "ES66 2100 0418 4012 3456 7891", pagable: false, bloqueado: true, motivo: "Inmo tiene los pagos bloqueados: litigio." },
    ];
    get.mockImplementation((r: string) => Promise.resolve(
      r === "/tesoreria/cuentas-bancarias/opciones" ? BANCOS : r.startsWith("/tesoreria/pagos/pendientes") ? PENDIENTES : []));
    post.mockResolvedValue({ fichero: "<xml/>", nombreArchivo: "pagos.xml", numeroPagos: 1, total: 121, omitidos: [], ibanCargo: "ES21 3058 0000 0000 0000 0001" });
    globalThis.URL.createObjectURL = vi.fn(() => "blob:x");
    globalThis.URL.revokeObjectURL = vi.fn();
    montar(RemesasPago);

    // Carga la lista del banco predeterminado (el ordenante) y la ofrece como banco de cargo.
    await waitFor(() => expect(get).toHaveBeenCalledWith("/tesoreria/pagos/pendientes?cuenta=b1"));
    expect((screen.getByLabelText("Cuenta de cargo") as HTMLSelectElement).value).toBe("b1");
    const filas = (await screen.findAllByRole("row")).slice(1);
    expect(filas.length).toBeGreaterThanOrEqual(4);
    expect(filas[0].textContent).toContain("Factura luz");
    expect(filas[0].textContent).toContain("E-55");
    expect(filas[0].textContent).toContain("2 de 2 plazos");
    expect(filas[0].textContent).toContain("ES91 2100 0418 4502 0005 1332");
    expect(filas[0].textContent).toMatch(/121,00\s€/);
    // En transferencia no se puede pagar a quien no tiene cuenta SEPA, ni a quien se paga desde otro banco o tiene los pagos bloqueados.
    expect(screen.queryByLabelText("Seleccionar Gasoil")).toBeNull();
    expect(screen.getByText("Sin cuenta SEPA")).toHaveAttribute("title", "Repsol no tiene una cuenta bancaria para pagarle.");
    expect(screen.queryByLabelText("Seleccionar Seguro")).toBeNull();
    expect(screen.getByText("Otra cuenta de cargo")).toHaveAttribute("title", expect.stringContaining("se le paga desde Santander"));
    expect(filas[2].textContent).toContain("Santander");
    expect(screen.queryByLabelText("Seleccionar Alquiler")).toBeNull();
    expect(screen.getByText("Pagos bloqueados")).toBeInTheDocument();

    // «Todos» solo marca los pagables en este formato.
    fireEvent.click(screen.getByLabelText("Seleccionar todos"));
    expect(screen.getByText(/1 seleccionada/)).toHaveTextContent(/121,00\s€/);
    fireEvent.click(screen.getByText("Generar fichero"));
    await waitFor(() => expect(post).toHaveBeenCalledWith("/tesoreria/transferencias", expect.objectContaining({ gastoIds: ["g1"], cuentaBancariaId: "b1" })));
    expect(await screen.findByText("ES21 3058 0000 0000 0000 0001")).toBeInTheDocument();
    expect(screen.getByText(/cargo en/)).toBeInTheDocument();

    // En confirming el que no tiene cuenta sí se puede pagar (el banco le paga de otra forma).
    fireEvent.change(screen.getByLabelText("Formato"), { target: { value: "confirming" } });
    expect(screen.getByLabelText("Seleccionar Gasoil")).toBeInTheDocument();
    expect(screen.queryByLabelText("Seleccionar Seguro")).toBeNull();
  });

  it("La remesa de pagos recarga la lista al cambiar el banco de cargo y filtra por vencimiento", async () => {
    const BANCOS = [
      { id: "b1", alias: "Cajamar", iban: "ES21 3058 0000 0000 0000 0001", banco: null, predeterminada: true, activa: true },
      { id: "b2", alias: "Santander", iban: "ES68 0049 0000 0000 0000 0002", banco: null, predeterminada: false, activa: true },
    ];
    get.mockImplementation((r: string) => Promise.resolve(r === "/tesoreria/cuentas-bancarias/opciones" ? BANCOS : []));
    montar(RemesasPago);
    await waitFor(() => expect(get).toHaveBeenCalledWith("/tesoreria/pagos/pendientes?cuenta=b1"));
    expect(await screen.findByText("Sin facturas pendientes de pago.")).toBeInTheDocument();

    fireEvent.change(screen.getByLabelText("Cuenta de cargo"), { target: { value: "b2" } });
    await waitFor(() => expect(get).toHaveBeenCalledWith("/tesoreria/pagos/pendientes?cuenta=b2"));
    fireEvent.change(screen.getByLabelText("Vencimiento hasta"), { target: { value: "2026-12-31" } });
    await waitFor(() => expect(get).toHaveBeenCalledWith("/tesoreria/pagos/pendientes?cuenta=b2&hasta=2026-12-31"));
    fireEvent.change(screen.getByLabelText("Cuenta de cargo"), { target: { value: "" } });
    await waitFor(() => expect(get).toHaveBeenCalledWith("/tesoreria/pagos/pendientes?hasta=2026-12-31"));
  });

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
