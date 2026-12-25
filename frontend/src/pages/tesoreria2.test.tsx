import { describe, it, expect, vi, beforeEach } from "vitest";
import { render, screen, fireEvent, waitFor } from "@testing-library/react";
import { ProveedorToast } from "../lib/toast";

const { get, post, del } = vi.hoisted(() => ({ get: vi.fn(), post: vi.fn(), del: vi.fn() }));
vi.mock("../lib/cliente", () => ({ api: { get, post, put: vi.fn(), del } }));

import { Pagos } from "./Pagos";
import { Financiacion } from "./Financiacion";
import { PrevisionTesoreria } from "./PrevisionTesoreria";
import { Conciliacion } from "./Conciliacion";
import { Remesas } from "./Remesas";

function montar(C: () => React.JSX.Element) {
  return render(<ProveedorToast><C /></ProveedorToast>);
}

const CARTERA_PAGOS = {
  alaFecha: "2026-12-20", totalPendiente: 181, totalVencido: 60.5,
  vencimientos: [
    { gastoId: "g1", concepto: "Factura luz", numeroFacturaProveedor: "E-55", proveedorNombre: "Endesa", fechaGasto: "2026-11-01", numero: 1, totalPlazos: 2, fecha: "2026-12-01", importe: 60.5, pendiente: 60.5, diasVencido: 19, tramo: "1-30 días" },
    { gastoId: "g1", concepto: "Factura luz", numeroFacturaProveedor: "E-55", proveedorNombre: "Endesa", fechaGasto: "2026-11-01", numero: 2, totalPlazos: 2, fecha: "2026-12-31", importe: 60.5, pendiente: 60.5, diasVencido: 0, tramo: "Por vencer" },
    { gastoId: "g2", concepto: "Gasoil", numeroFacturaProveedor: null, proveedorNombre: "Repsol", fechaGasto: "2026-12-10", numero: 1, totalPlazos: 1, fecha: "2026-12-25", importe: 60, pendiente: 60, diasVencido: 0, tramo: "Por vencer" },
  ],
};

describe("Tesorería (2): pagos, financiación, previsión, conciliación, remesas", () => {
  beforeEach(() => { get.mockReset(); post.mockReset(); del.mockReset(); });

  it("Pagos lista la cartera plazo a plazo y paga el pendiente del plazo elegido", async () => {
    get.mockImplementation((r: string) => Promise.resolve(r === "/informes/cartera-pagos" ? CARTERA_PAGOS : []));
    post.mockResolvedValue({});
    montar(Pagos);
    expect(await screen.findByText("Vencido: 60,50 €")).toBeInTheDocument();
    expect(screen.getByText("Pendiente total: 181,00 €")).toBeInTheDocument();
    // Un gasto a dos plazos sale en dos filas, cada una con su vencimiento.
    expect(screen.getByText("1/2")).toBeInTheDocument();
    expect(screen.getByText("2/2")).toBeInTheDocument();
    expect(screen.getByText("Vencido 19 d")).toBeInTheDocument();
    expect(screen.getAllByText("Fra. E-55 · 01/11/2026")).toHaveLength(2);
    expect(get).not.toHaveBeenCalledWith(expect.stringMatching(/\/saldo$/));

    fireEvent.click(screen.getByText("2/2"));
    expect((await screen.findByLabelText("Importe (€)") as HTMLInputElement).value).toBe("60.5");
    expect(screen.getByRole("dialog")).toHaveTextContent("importe pendiente 60,50 €. Plazo 2 de 2, vence el 31/12/2026.");
    fireEvent.click(screen.getByText("Registrar pago"));
    await waitFor(() => expect(post).toHaveBeenCalledWith("/pagos", expect.objectContaining({ gastoId: "g1", importe: 60.5 })));
  });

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
    montar(Remesas);
    fireEvent.click(await screen.findByRole("button", { name: "Pagos a proveedores" }));

    // Carga la lista del banco predeterminado (el ordenante) y la ofrece como banco de cargo.
    await waitFor(() => expect(get).toHaveBeenCalledWith("/tesoreria/pagos/pendientes?cuenta=b1"));
    expect((screen.getByLabelText("Banco de cargo") as HTMLSelectElement).value).toBe("b1");
    const filas = (await screen.findAllByRole("row")).slice(1);
    expect(filas).toHaveLength(4);
    expect(filas[0].textContent).toContain("Factura luz");
    expect(filas[0].textContent).toContain("Fra. E-55");
    expect(filas[0].textContent).toContain("2 de 2 plazos");
    expect(filas[0].textContent).toContain("ES91 2100 0418 4502 0005 1332");
    expect(filas[0].textContent).toMatch(/121,00\s€/);
    // En transferencia no se puede pagar a quien no tiene cuenta SEPA, ni a quien se paga desde otro banco o tiene los pagos bloqueados.
    expect(screen.getByLabelText("Seleccionar Gasoil")).toBeDisabled();
    expect(screen.getByText("Sin cuenta SEPA")).toHaveAttribute("title", "Repsol no tiene una cuenta bancaria para pagarle.");
    expect(screen.getByLabelText("Seleccionar Seguro")).toBeDisabled();
    expect(screen.getByText("Otro banco de cargo")).toHaveAttribute("title", expect.stringContaining("se le paga desde Santander"));
    expect(filas[2].textContent).toContain("Santander");
    expect(screen.getByLabelText("Seleccionar Alquiler")).toBeDisabled();
    expect(screen.getByText("Pagos bloqueados")).toBeInTheDocument();

    // «Todos» solo marca los pagables en este formato.
    fireEvent.click(screen.getByLabelText("Seleccionar todos"));
    expect(screen.getByText(/1 seleccionados/)).toHaveTextContent(/121,00\s€/);
    fireEvent.click(screen.getByText("Generar fichero"));
    await waitFor(() => expect(post).toHaveBeenCalledWith("/tesoreria/transferencias", expect.objectContaining({ gastoIds: ["g1"], cuentaBancariaId: "b1" })));
    expect(await screen.findByText("ES21 3058 0000 0000 0000 0001")).toBeInTheDocument();
    expect(screen.getByText(/cargo en/)).toBeInTheDocument();

    // En confirming el que no tiene cuenta sí se puede pagar (el banco le paga de otra forma).
    fireEvent.change(screen.getByLabelText("Formato"), { target: { value: "confirming" } });
    expect(screen.getByLabelText("Seleccionar Gasoil")).not.toBeDisabled();
    expect(screen.getByLabelText("Seleccionar Seguro")).toBeDisabled();
  });

  it("La remesa de pagos recarga la lista al cambiar el banco de cargo y filtra por vencimiento", async () => {
    const BANCOS = [
      { id: "b1", alias: "Cajamar", iban: "ES21 3058 0000 0000 0000 0001", banco: null, predeterminada: true, activa: true },
      { id: "b2", alias: "Santander", iban: "ES68 0049 0000 0000 0000 0002", banco: null, predeterminada: false, activa: true },
    ];
    get.mockImplementation((r: string) => Promise.resolve(r === "/tesoreria/cuentas-bancarias/opciones" ? BANCOS : []));
    montar(Remesas);
    fireEvent.click(await screen.findByRole("button", { name: "Pagos a proveedores" }));
    await waitFor(() => expect(get).toHaveBeenCalledWith("/tesoreria/pagos/pendientes?cuenta=b1"));
    expect(await screen.findByText("No hay gastos pendientes de pago.")).toBeInTheDocument();

    fireEvent.change(screen.getByLabelText("Banco de cargo"), { target: { value: "b2" } });
    await waitFor(() => expect(get).toHaveBeenCalledWith("/tesoreria/pagos/pendientes?cuenta=b2"));
    fireEvent.change(screen.getByLabelText("Vencen hasta"), { target: { value: "2026-12-31" } });
    await waitFor(() => expect(get).toHaveBeenCalledWith("/tesoreria/pagos/pendientes?cuenta=b2&hasta=2026-12-31"));
    fireEvent.change(screen.getByLabelText("Banco de cargo"), { target: { value: "" } });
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

  it("Remesas selecciona vencimientos libres y genera el fichero SEPA de adeudos", async () => {
    const createURL = vi.fn(() => "blob:x");
    Object.defineProperty(URL, "createObjectURL", { value: createURL, configurable: true });
    Object.defineProperty(URL, "revokeObjectURL", { value: vi.fn(), configurable: true });
    const venc = (numero: number, extra: object = {}) => ({ tipo: "Factura", documentoId: "f1", numero, totalPlazos: 3, referencia: "FA2026/000001", clienteNombre: "ACME SL",
      fechaVencimiento: `2026-1${numero}-01`, pendiente: 121, domiciliable: true, motivo: null, remesaId: null, remesaNumero: null, ...extra });
    get.mockImplementation((r: string) => {
      if (r.startsWith("/tesoreria/remesas/vencimientos")) return Promise.resolve([
        venc(1, { remesaId: "r1", remesaNumero: 4 }), venc(2), venc(3),
        { ...venc(1), documentoId: "f2", referencia: "FA2026/000002", totalPlazos: 1, domiciliable: false, motivo: "el cliente no tiene IBAN y mandato de domiciliación." },
      ]);
      return Promise.resolve([]);
    });
    post.mockResolvedValue({ ficheroXml: "<Document/>", nombreArchivo: "remesa-0005.xml", numeroAdeudos: 2, total: 242, omitidas: [] });
    montar(Remesas);
    expect(await screen.findByText("En remesa nº 4")).toBeInTheDocument();
    expect(screen.getByText("Sin domiciliación")).toHaveAttribute("title", "el cliente no tiene IBAN y mandato de domiciliación.");
    expect(screen.getByLabelText("Seleccionar FA2026/000001 plazo 1")).toBeDisabled();
    fireEvent.click(screen.getByLabelText("Seleccionar todos"));
    expect(screen.getByText(/2 seleccionados/)).toBeInTheDocument();
    fireEvent.click(screen.getByText("Generar fichero"));
    await waitFor(() => expect(post).toHaveBeenCalledWith("/tesoreria/remesa", expect.objectContaining({
      vencimientos: [{ tipo: "Factura", documentoId: "f1", numero: 2 }, { tipo: "Factura", documentoId: "f1", numero: 3 }],
    })));
    expect(await screen.findByText("remesa-0005.xml")).toBeInTheDocument();
  });

  it("Remesas SEPA: muestra el mandato de cada vencimiento y, con un esquema elegido, solo deja remesar los suyos", async () => {
    Object.defineProperty(URL, "createObjectURL", { value: vi.fn(() => "blob:x"), configurable: true });
    Object.defineProperty(URL, "revokeObjectURL", { value: vi.fn(), configurable: true });
    const venc = (doc: string, ref: string, esquema: string, extra: object = {}) => ({ tipo: "Factura", documentoId: doc, numero: 1, totalPlazos: 1, referencia: ref,
      clienteNombre: "ACME SL", fechaVencimiento: "2027-01-10", pendiente: 100, domiciliable: true, motivo: null, remesaId: null, remesaNumero: null,
      mandatoReferencia: `MND-${doc}`, esquema, secuencia: "FRST", iban: "ES91 2100 0418 4502 0005 1332", ...extra });
    get.mockImplementation((r: string) => Promise.resolve(r.startsWith("/tesoreria/remesas/vencimientos")
      ? [venc("f1", "FA2026/000001", "CORE"), venc("f2", "FA2026/000002", "B2B", { secuencia: "RCUR" })]
      : []));
    post.mockResolvedValue({ ficheroXml: "<Document/>", nombreArchivo: "remesa-0006.xml", numeroAdeudos: 1, total: 100, omitidas: [] });
    montar(Remesas);
    expect(await screen.findByText("MND-f1")).toBeInTheDocument();
    expect(screen.getByText("MND-f2")).toBeInTheDocument();
    expect(screen.getByText("RCUR")).toBeInTheDocument();

    fireEvent.change(screen.getByLabelText("Esquema"), { target: { value: "B2B" } });
    expect(screen.getByLabelText("Seleccionar FA2026/000001 plazo 1")).toBeDisabled();
    expect(screen.getByText("Remesa CORE")).toBeInTheDocument();
    fireEvent.click(screen.getByLabelText("Seleccionar todos"));
    expect(screen.getByText(/1 seleccionados/)).toBeInTheDocument();
    fireEvent.click(screen.getByText("Generar fichero"));
    await waitFor(() => expect(post).toHaveBeenCalledWith("/tesoreria/remesa", expect.objectContaining({
      esquema: "B2B", vencimientos: [{ tipo: "Factura", documentoId: "f2", numero: 1 }],
    })));
  });

  it("Remesas: se abonan en el banco propio predeterminado o el elegido, y quien se cobra por otro banco queda fuera", async () => {
    Object.defineProperty(URL, "createObjectURL", { value: vi.fn(() => "blob:x"), configurable: true });
    Object.defineProperty(URL, "revokeObjectURL", { value: vi.fn(), configurable: true });
    const BANCOS = [
      { id: "bp1", alias: "Santander", iban: "ES91 0049 1500 0512 3456 7892", banco: "Santander", predeterminada: true, activa: true },
      { id: "bp2", alias: "Sabadell", iban: "ES80 0081 0216 7300 0123 4567", banco: "Sabadell", predeterminada: false, activa: true },
      { id: "bp3", alias: "Cerrada", iban: "ES12 0000 0000 0000 0000 0000", banco: null, predeterminada: false, activa: false },
    ];
    const venc = (doc: string, extra: object = {}) => ({ tipo: "Factura", documentoId: doc, numero: 1, totalPlazos: 1, referencia: `FA2026/${doc}`,
      clienteNombre: `Cliente ${doc}`, fechaVencimiento: "2027-01-10", pendiente: 100, domiciliable: true, motivo: null, remesaId: null, remesaNumero: null,
      mandatoReferencia: `MND-${doc}`, esquema: "CORE", secuencia: "FRST", ...extra });
    get.mockImplementation((r: string) => {
      if (r === "/tesoreria/cuentas-bancarias/opciones") return Promise.resolve(BANCOS);
      if (r.startsWith("/tesoreria/remesas/vencimientos")) {
        const enSabadell = r.includes("cuenta=bp2");
        return Promise.resolve([
          venc("f1"),
          venc("f2", enSabadell
            ? { bancoPropioId: "bp1", bancoPropio: "Santander", domiciliable: false, motivo: "se le cobra por Santander: va en una remesa de esa cuenta." }
            : { bancoPropioId: "bp1", bancoPropio: "Santander" }),
        ]);
      }
      return Promise.resolve([]);
    });
    post.mockResolvedValue({ ficheroXml: "<Document/>", nombreArchivo: "remesa-0007.xml", numeroAdeudos: 1, total: 100, omitidas: [] });
    montar(Remesas);

    expect(await screen.findByText("MND-f2")).toBeInTheDocument();
    const banco = screen.getByLabelText("Banco de abono") as HTMLSelectElement;
    await waitFor(() => expect(banco.value).toBe("bp1"));
    expect(Array.from(banco.options).map((o) => o.textContent)).toEqual([
      "El IBAN de los datos de cobro", "Santander · ES91 0049 1500 0512 3456 7892", "Sabadell · ES80 0081 0216 7300 0123 4567",
    ]);
    expect(get.mock.calls.some((c) => String(c[0]).startsWith("/tesoreria/remesas/vencimientos") && String(c[0]).includes("cuenta=bp1"))).toBe(true);
    // Sin cuenta elegida todavía no se pide la lista (no se mostraría una que luego cambia).
    expect(get.mock.calls.some((c) => String(c[0]).startsWith("/tesoreria/remesas/vencimientos") && !String(c[0]).includes("cuenta="))).toBe(false);
    expect(screen.getByText("Santander", { selector: ".pill" })).toBeInTheDocument();

    fireEvent.change(banco, { target: { value: "bp2" } });
    expect(await screen.findByText("Sin domiciliación")).toHaveAttribute("title", "se le cobra por Santander: va en una remesa de esa cuenta.");
    expect(screen.getByLabelText("Seleccionar FA2026/f2 plazo 1")).toBeDisabled();
    fireEvent.click(screen.getByLabelText("Seleccionar todos"));
    fireEvent.click(screen.getByText("Generar fichero"));
    await waitFor(() => expect(post).toHaveBeenCalledWith("/tesoreria/remesa", expect.objectContaining({
      cuentaBancariaId: "bp2", vencimientos: [{ tipo: "Factura", documentoId: "f1", numero: 1 }],
    })));

    fireEvent.change(banco, { target: { value: "" } });
    await waitFor(() => expect(get.mock.calls.some((c) => String(c[0]) === "/tesoreria/remesas/vencimientos?formato=SepaXml")).toBe(true));
  });

  it("Remesas generadas: abre una remesa, devuelve un adeudo con su motivo y la marca cobrada", async () => {
    const linea = (id: string, estado = "Incluida") => ({ id, descripcion: `FA2026/000001 · plazo ${id}/3`, clienteNombre: "ACME SL", fechaVencimiento: "2027-01-01",
      fechaCargo: "2027-01-01", importe: 121, identificadorAdeudo: `FA2026/000001-${id}`, estado, movimientoId: null, motivoDevolucion: estado === "Devuelta" ? "AM04" : null,
      mandatoReferencia: "MND-77", iban: "ES91 2100 0418 4502 0005 1332", secuencia: id === "1" ? "FRST" : "RCUR" });
    const remesa = { id: "r1", numero: 4, formato: "SepaXml", esquema: "CORE", secuencia: "OOFF", estado: "Generada", nombreArchivo: "remesa-0004.xml",
      creadoEn: "2026-12-19T10:00:00Z", fechaCargo: "2027-01-01", fechaCobro: null, numeroAdeudos: 2, devueltos: 0, total: 242, motivoAnulacion: null };
    get.mockImplementation((r: string) => {
      if (r === "/tesoreria/remesas") return Promise.resolve([remesa]);
      if (r === "/tesoreria/remesas/r1") return Promise.resolve({ ...remesa, lineas: [linea("1"), linea("2")] });
      return Promise.resolve([]);
    });
    post.mockImplementation((r: string) => Promise.resolve(r.endsWith("/devolver")
      ? { ...remesa, devueltos: 1, total: 121, lineas: [linea("1", "Devuelta"), linea("2")] }
      : { ...remesa, estado: "Cobrada", fechaCobro: "2027-01-02", lineas: [linea("1", "Devuelta"), linea("2")] }));
    vi.spyOn(window, "confirm").mockReturnValue(true);
    montar(Remesas);
    fireEvent.click(await screen.findByText("Remesas generadas"));
    fireEvent.click(await screen.findByText("4"));
    expect(await screen.findByText("FA2026/000001 · plazo 1/3")).toBeInTheDocument();
    expect(screen.getAllByText("MND-77")).toHaveLength(2);
    expect(screen.getByText("FRST")).toBeInTheDocument();
    expect(screen.getByText("RCUR")).toBeInTheDocument();

    fireEvent.click(screen.getAllByText("Devolver")[0]);
    fireEvent.change(screen.getByLabelText("Motivo"), { target: { value: "AM04" } });
    fireEvent.click(screen.getByText("Confirmar"));
    await waitFor(() => expect(post).toHaveBeenCalledWith("/tesoreria/remesas/r1/lineas/1/devolver", { motivo: "AM04" }));
    expect(await screen.findByText("Devuelto")).toBeInTheDocument();

    fireEvent.click(screen.getByText("Marcar cobrada"));
    await waitFor(() => expect(post).toHaveBeenCalledWith("/tesoreria/remesas/r1/cobrar", { fecha: null }));
  });
});
