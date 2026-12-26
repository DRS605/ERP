import { describe, it, expect, vi, beforeEach } from "vitest";
import { render, screen, fireEvent, waitFor, within } from "@testing-library/react";
import { ProveedorToast } from "../lib/toast";
import { formatearCelda, totalesInforme, filasTexto, type ColumnaInforme } from "../components/ReportGrid";
import { eur, cantidad } from "../lib/format";

const { get, post, put, del } = vi.hoisted(() => ({ get: vi.fn(), post: vi.fn(), put: vi.fn(), del: vi.fn() }));
vi.mock("../lib/cliente", () => ({ api: { get, post, put, del } }));

import { areasDeRuta } from "../lib/navegacion";
import { Informes } from "./Informes";
import { MemoryRouter, useLocation } from "react-router-dom";

function montar() {
  return render(<ProveedorToast><Informes /></ProveedorToast>);
}

describe("ReportGrid helpers", () => {
  it("formatea moneda, número, porcentaje y fecha", () => {
    expect(formatearCelda(1234.5, "moneda")).toBe(eur(1234.5));
    expect(formatearCelda(2, "numero")).toBe(cantidad(2));
    expect(formatearCelda(12.34, "porcentaje")).toBe("12,3 %");
    expect(formatearCelda("2026-12-01", "fecha")).toBe("01/12/2026");
    expect(formatearCelda(null, "texto")).toBe("—");
  });
  it("suma sólo las columnas numéricas", () => {
    const cols: ColumnaInforme[] = [{ clave: "n", titulo: "N" }, { clave: "x", titulo: "X", tipo: "moneda" }];
    const filas = [{ n: "a", x: 10 }, { n: "b", x: 5 }];
    expect(totalesInforme(cols, filas)).toEqual({ x: 15 });
    expect(filasTexto(cols, filas)[0]).toEqual(["a", eur(10)]);
  });
});

describe("Informes: hub de reporting", () => {
  beforeEach(() => { get.mockReset(); post.mockReset(); del.mockReset(); });

  it("genera el informe del beneficio del periodo y muestra totales", async () => {
    get.mockImplementation((r: string) => {
      if (r === "/clientes" || r === "/proveedores") return Promise.resolve([]);
      if (r.startsWith("/informes/vistas")) return Promise.resolve([]);
      if (r.startsWith("/informes/beneficio")) return Promise.resolve({ desde: "2026-01-01", hasta: "2026-12-31", porProducto: [
        { descripcion: "ACME", cantidad: 3, ingresos: 1000, coste: 700, margen: 300 },
        { descripcion: "OTRO SL", cantidad: 1, ingresos: 210, coste: 100, margen: 110 },
      ] });
      return Promise.resolve([]);
    });
    montar();
    fireEvent.click(screen.getByRole("button", { name: "Beneficio del periodo" }));
    fireEvent.click(screen.getByText("Generar"));
    expect(await screen.findByText("ACME")).toBeInTheDocument();
    expect(screen.getByText("OTRO SL")).toBeInTheDocument();
    // fila de totales: suma de los ingresos = 1210
    expect(screen.getByText(/1\.210,00/)).toBeInTheDocument();
  });

  it("los informes de ventas llevan a la pantalla de análisis", async () => {
    get.mockResolvedValue([]);
    const Donde = () => { const l = useLocation(); return <output>{l.pathname + l.search}</output>; };
    render(<ProveedorToast><MemoryRouter initialEntries={["/informes"]}><Informes /><Donde /></MemoryRouter></ProveedorToast>);
    fireEvent.click(screen.getByRole("button", { name: "Ventas por cliente" }));
    expect(await screen.findByText("/analisis-ventas?informe=ventas-cliente")).toBeInTheDocument();
    fireEvent.change(screen.getByLabelText("Informe"), { target: { value: "/analisis-ventas?informe=abc-articulos" } });
    expect(await screen.findByText("/analisis-ventas?informe=abc-articulos")).toBeInTheDocument();
    fireEvent.click(screen.getByRole("button", { name: "Compras por proveedor" }));
    expect(await screen.findByText("/analisis-compras?informe=compras-proveedor")).toBeInTheDocument();
  });

  it("cambia de informe en la barra lateral y guarda una vista", async () => {
    get.mockImplementation((r: string) => {
      if (r === "/clientes" || r === "/proveedores") return Promise.resolve([]);
      if (r.startsWith("/informes/vistas")) return Promise.resolve([]);
      if (r.startsWith("/informes/aging-cartera")) return Promise.resolve({ aLaFecha: "2026-12-17", totalPendiente: 500, aFavor: 60.5, tramos: [{ tramo: "Por vencer", numDocumentos: 2, importe: 500 }] });
      return Promise.resolve([]);
    });
    post.mockResolvedValue({});
    montar();
    fireEvent.click(screen.getByRole("button", { name: "Aging de cartera" }));
    fireEvent.click(screen.getByText("Generar"));
    expect(await screen.findByText("Por vencer")).toBeInTheDocument();
    expect((await screen.findByText("A favor de los clientes")).closest("tr")!.textContent!.replace(/\u00a0/g, " ")).toContain("−60,50 €");
    fireEvent.click(screen.getByText("Guardar vista"));
    fireEvent.change(await screen.findByLabelText("Nombre"), { target: { value: "Mi aging" } });
    fireEvent.click(screen.getByText("Guardar"));
    await waitFor(() => expect(post).toHaveBeenCalledWith("/informes/vistas", expect.objectContaining({ pantalla: "aging-cartera", nombre: "Mi aging" })));
  });

  it("Modelo 303 muestra el resumen de casillas por concepto", async () => {
    get.mockImplementation((r: string) => {
      if (r === "/clientes" || r === "/proveedores") return Promise.resolve([]);
      if (r.startsWith("/informes/vistas")) return Promise.resolve([]);
      if (r.startsWith("/informes/resumen-trimestral")) return Promise.resolve({ modelo303: { ivaDevengadoBase: 1000, ivaDevengadoCuota: 210, ivaDeducibleBase: 400, ivaDeducibleCuota: 84, resultado: 126 }, modelo130: { resultado: 50 } });
      return Promise.resolve([]);
    });
    montar();
    fireEvent.click(screen.getByRole("button", { name: "Modelo 303 · IVA trimestral" }));
    fireEvent.click(screen.getByText("Generar"));
    expect(await screen.findByText("Resultado modelo 303")).toBeInTheDocument();
    expect(screen.getByText("IVA devengado · cuota")).toBeInTheDocument();
  });

  it("Modelo 303 lleva las compensaciones REAGP en la casilla 42, aparte del IVA soportado", async () => {
    get.mockImplementation((r: string) => {
      if (r === "/clientes" || r === "/proveedores") return Promise.resolve([]);
      if (r.startsWith("/informes/vistas")) return Promise.resolve([]);
      if (r.startsWith("/informes/resumen-trimestral")) return Promise.resolve({ modelo303: { ivaDevengadoBase: 0, ivaDevengadoCuota: 0, ivaDeducibleBase: 400,
        ivaDeducibleCuota: 84, comprasReagpBase: 1000, compensacionesReagp: 120, totalADeducir: 204, resultado: -204 }, modelo130: { resultado: 0 } });
      return Promise.resolve([]);
    });
    montar();
    fireEvent.click(screen.getByRole("button", { name: "Modelo 303 · IVA trimestral" }));
    fireEvent.click(screen.getByText("Generar"));
    const fila = (await screen.findByText("Compensaciones REAGP (casilla 42)")).closest("tr")!;
    expect(fila.textContent).toContain(eur(120));
    expect(screen.getByText("Compras a agricultores del REAGP · base").closest("tr")!.textContent).toContain(eur(1000));
    expect(screen.getByText("Total a deducir").closest("tr")!.textContent).toContain(eur(204));
  });

  it("Modelo 390 lleva las casillas 60 y 61 de las compras al REAGP", async () => {
    get.mockImplementation((r: string) => {
      if (r === "/clientes" || r === "/proveedores") return Promise.resolve([]);
      if (r.startsWith("/informes/vistas")) return Promise.resolve([]);
      if (r.startsWith("/informes/declaracion-anual")) return Promise.resolve({ modelo390: { ivaDevengadoCuota: 630, ivaDeducibleCuota: 210, comprasReagpBase: 2000,
        compensacionesReagp: 240, totalADeducir: 450, resultado: 180 }, modelo347: { clientes: [], proveedores: [] } });
      return Promise.resolve([]);
    });
    montar();
    fireEvent.click(screen.getByRole("button", { name: "Modelo 390 · IVA anual" }));
    fireEvent.click(screen.getByText("Generar"));
    expect((await screen.findByText("Compras que originan compensaciones REAGP (casilla 60)")).closest("tr")!.textContent).toContain(eur(2000));
    expect(screen.getByText("Compensaciones REAGP (casilla 61)").closest("tr")!.textContent).toContain(eur(240));
  });

  it("el libro de recibidas muestra el tipo de documento, el porcentaje y la compensación REAGP en su columna", async () => {
    get.mockImplementation((r: string) => {
      if (r === "/clientes" || r === "/proveedores") return Promise.resolve([]);
      if (r.startsWith("/informes/vistas")) return Promise.resolve([]);
      if (r.startsWith("/informes/libro-iva")) return Promise.resolve(r.includes("tipo=Soportado")
        ? { tipo: "Soportado", desde: "2026-01-01", hasta: "2026-12-31", totalBase: 1400, totalCuota: 84, totalCompensacion: 120, asientos: [
          { fecha: "2026-02-10", documento: "RC2026/000001", tipoDocumento: "Recibo REAGP", tercero: "Joaquín Pérez Lloret", nif: "11111111H", base: 1000, porcentaje: 12, cuota: 0, compensacion: 120 },
          { fecha: "2026-02-12", documento: "F-77", tipoDocumento: "Factura", tercero: "Envases del Turia SL", nif: "B46000001", base: 400, porcentaje: 21, cuota: 84, compensacion: 0 }] }
        : { tipo: "Repercutido", desde: "2026-01-01", hasta: "2026-12-31", totalBase: 0, totalCuota: 0, asientos: [] });
      return Promise.resolve([]);
    });
    montar();
    fireEvent.click(screen.getByRole("button", { name: "Libro registro de IVA" }));
    fireEvent.change(screen.getByLabelText("Libro"), { target: { value: "Soportado" } });
    fireEvent.click(screen.getByText("Generar"));
    const recibo = (await screen.findByText("RC2026/000001")).closest("tr")!;
    expect(get).toHaveBeenCalledWith(expect.stringContaining("/informes/libro-iva?tipo=Soportado"));
    expect(screen.getByRole("columnheader", { name: "Compensación" })).toBeInTheDocument();
    expect(recibo.textContent).toContain("Recibo REAGP");
    expect(recibo.textContent).toContain("12 %");
    expect(recibo.textContent).toContain(eur(120));
  });

  it("en una pantalla estrecha el informe se elige en una lista", async () => {
    get.mockResolvedValue([]);
    montar();
    const lista = screen.getByLabelText("Informe");
    expect(within(lista).getByRole("group", { name: "Fiscal · AEAT" })).toBeInTheDocument();
    fireEvent.change(lista, { target: { value: "modelo-390" } });
    expect(await screen.findByRole("heading", { level: 1, name: "Modelo 390 · IVA anual" })).toBeInTheDocument();
  });

  it("el libro de expedidas no lleva las columnas de recibidas", async () => {
    get.mockImplementation((r: string) => {
      if (r === "/clientes" || r === "/proveedores") return Promise.resolve([]);
      if (r.startsWith("/informes/vistas")) return Promise.resolve([]);
      if (r.startsWith("/informes/libro-iva")) return Promise.resolve({ tipo: "Repercutido", desde: "2026-01-01", hasta: "2026-12-31", totalBase: 100, totalCuota: 21,
        asientos: [{ fecha: "2026-02-10", documento: "FA2026/000001", tercero: "Cliente SL", nif: "B12345674", base: 100, cuota: 21 }] });
      return Promise.resolve([]);
    });
    montar();
    fireEvent.click(screen.getByRole("button", { name: "Libro registro de IVA" }));
    fireEvent.click(screen.getByText("Generar"));
    expect(await screen.findByText("FA2026/000001")).toBeInTheDocument();
    expect(screen.queryByRole("columnheader", { name: "Compensación" })).toBeNull();
  });

  it("el libro de expedidas enseña la fecha de entrega si no es la de la factura", async () => {
    get.mockImplementation((r: string) => Promise.resolve(r.startsWith("/informes/libro-iva") ? { tipo: "Repercutido", totalBase: 300, totalCuota: 63, asientos: [
      { fecha: "2026-04-03", fechaOperacion: "2026-03-31", documento: "FA2026/000001", tercero: "Cliente SL", nif: "B12345674", base: 100, cuota: 21 },
      { fecha: "2026-03-10", fechaOperacion: null, documento: "FA2026/000002", tercero: "Cliente SL", nif: "B12345674", base: 200, cuota: 42 }] } : []));
    montar();
    fireEvent.click(screen.getByRole("button", { name: "Libro registro de IVA" }));
    fireEvent.click(screen.getByText("Generar"));
    const entregada = (await screen.findByText("FA2026/000001")).closest("tr")!;
    expect(screen.getByRole("columnheader", { name: "Operación" })).toBeInTheDocument();
    expect(within(entregada).getByText("31/03/2026")).toBeInTheDocument();
    expect(screen.getByText("FA2026/000002").closest("tr")).not.toHaveTextContent(/undefined|null|Invalid/);
  });

  it("el 303 explica las facturas con fecha de un trimestre y entrega de otro", async () => {
    get.mockImplementation((r: string) => Promise.resolve(r.startsWith("/informes/resumen-trimestral")
      ? { modelo303: { ivaDevengadoBase: 1000, ivaDevengadoCuota: 210, facturasDeOtraFecha: 1, cuotaDeOtraFecha: 210, facturasDeOtroTrimestre: 2, cuotaDeOtroTrimestre: 42 }, modelo130: {} } : []));
    montar();
    fireEvent.click(screen.getByRole("button", { name: "Modelo 303 · IVA trimestral" }));
    fireEvent.click(screen.getByText("Generar"));
    expect(await screen.findByText(/^1 factura con fecha de otro trimestre incluida por fecha de entrega: 210,00\s€ de IVA\.$/)).toBeInTheDocument();
    expect(screen.getByText(/^2 facturas con fecha de este trimestre excluidas por fecha de entrega \(42,00\s€ de IVA\)\.$/)).toBeInTheDocument();
  });

  it("Modelo 347 muestra los terceros con clave, provincia y trimestres, y avisa de lo excluido", async () => {
    get.mockImplementation((r: string) => {
      if (r === "/clientes" || r === "/proveedores") return Promise.resolve([]);
      if (r.startsWith("/informes/vistas")) return Promise.resolve([]);
      if (r.startsWith("/informes/declaracion-anual")) return Promise.resolve({
        modelo390: {},
        modelo347: {
          anio: 2026, umbral: 3005.06, documentosConRetencion: 2, documentosExtranjero: 1, documentosExcluidosFicha: 3,
          clientes: [{ nombre: "Gran Cliente SL", nif: "A11111111", claveOperacion: "B", codigoProvincia: "46", t1: 6050, t2: 0, t3: 0, t4: 0, importeAnual: 6050 }],
          proveedores: [{ nombre: "Taller sin ficha", nif: "B55555555", claveOperacion: "A", codigoProvincia: "99", t1: 0, t2: 4235, t3: 0, t4: 0, importeAnual: 4235 }],
        },
      });
      return Promise.resolve([]);
    });
    montar();
    fireEvent.click(screen.getByRole("button", { name: /Modelo 347/ }));
    fireEvent.click(screen.getByText("Generar"));
    expect(await screen.findByText("Gran Cliente SL")).toBeInTheDocument();
    expect(get).toHaveBeenCalledWith(expect.stringMatching(/^\/informes\/declaracion-anual\?anio=\d{4}$/));
    expect(screen.getByText("46")).toBeInTheDocument();
    expect(screen.getByText(/2 documentos con retención de IRPF excluidos/)).toBeInTheDocument();
    expect(screen.getByText(/1 documento con un tercero de fuera de España excluido/)).toBeInTheDocument();
    expect(screen.getByText(/3 documentos de terceros marcados «Excluir del modelo 347»/)).toBeInTheDocument();
    expect(screen.getByText(/1 tercero sin provincia \(Taller sin ficha\)/)).toBeInTheDocument();
  });

  it("Modelo 349 enseña lo que corrige de otros trimestres y avisa de los abonos que no dicen qué corrigen", async () => {
    get.mockImplementation((r: string) => {
      if (r === "/clientes" || r === "/proveedores") return Promise.resolve([]);
      if (r.startsWith("/informes/vistas")) return Promise.resolve([]);
      if (r.startsWith("/informes/modelo-349")) return Promise.resolve({ anio: 2026, trimestre: 1, periodo: "1T", baseTotal: 900,
        operadores: [{ clave: "E", nifIva: "IT22222222222", nombre: "Vendite SRL", baseImponible: 900 }],
        rectificaciones: [{ clave: "E", nifIva: "FR22222222222", nombre: "Ventes SARL", ejercicio: 2025, periodo: "4T", baseRectificada: 800, baseAnterior: 1000 }],
        negativos: [{ clave: "E", nifIva: "DE111111111", nombre: "Abono GmbH", baseImponible: -250 }] });
      return Promise.resolve([]);
    });
    montar();
    fireEvent.click(screen.getByRole("button", { name: /Modelo 349/ }));
    fireEvent.click(screen.getByText("Generar"));
    // Donde no hay dato no pone un cero.
    expect([...(await screen.findByText("Vendite SRL")).closest("tr")!.children].slice(-3).map((c) => c.textContent)).toEqual(["", "", ""]);
    const corrige = screen.getByText("Ventes SARL").closest("tr")!;
    expect(corrige).toHaveTextContent("4T de 2025");
    expect(corrige.textContent!.replace(/\u00a0/g, " ")).toMatch(/800,00 €.*1\.?000,00 €/);
    expect(screen.getByText(/1 operador tiene base negativa en el trimestre \(Abono GmbH DE111111111\) por abonos sin factura rectificada/)).toBeInTheDocument();
  });

  it("el fichero AEAT pide justificante, sustitutiva y contacto y los manda en la petición", async () => {
    get.mockImplementation((r: string) => Promise.resolve(r.startsWith("/informes/vistas") ? [] : []));
    const fetchMock = vi.fn().mockResolvedValue(new Response("1347", { status: 200 }));
    vi.stubGlobal("fetch", fetchMock);
    const crear = vi.fn(() => "blob:x");
    URL.createObjectURL = crear;
    URL.revokeObjectURL = vi.fn();
    const clicEnlace = vi.spyOn(HTMLAnchorElement.prototype, "click").mockImplementation(() => {});
    try {
      montar();
      fireEvent.click(screen.getByRole("button", { name: /Modelo 347/ }));
      fireEvent.click(await screen.findByText("Descargar fichero AEAT"));
      fireEvent.change(await screen.findByLabelText("Sustituye a la declaración nº"), { target: { value: "3472026000001" } });
      fireEvent.change(screen.getByLabelText("Persona de contacto"), { target: { value: "Ana Pérez" } });
      fireEvent.click(screen.getByText("Descargar"));
      await waitFor(() => expect(fetchMock).toHaveBeenCalled());
      const url = String(fetchMock.mock.calls[0][0]);
      expect(url).toMatch(/^\/informes\/modelo-347\/fichero\?anio=\d{4}&sustituye=3472026000001&contacto=Ana\+P%C3%A9rez$/);
      expect(url).not.toContain("justificante=");
      await waitFor(() => expect(screen.queryByLabelText("Sustituye a la declaración nº")).not.toBeInTheDocument());
      expect(crear).toHaveBeenCalled();
      expect(clicEnlace).toHaveBeenCalled();
    } finally {
      clicEnlace.mockRestore();
      vi.unstubAllGlobals();
    }
  });

  it("si el servidor rechaza el justificante el diálogo sigue abierto y se ve el motivo", async () => {
    get.mockImplementation((r: string) => Promise.resolve(r.startsWith("/informes/vistas") ? [] : []));
    const problema = JSON.stringify({ title: "El nº de justificante debe tener 13 cifras y empezar por 190." });
    vi.stubGlobal("fetch", vi.fn().mockResolvedValue(new Response(problema, { status: 400, headers: { "Content-Type": "application/problem+json" } })));
    try {
      montar();
      fireEvent.click(screen.getByRole("button", { name: /Modelo 190/ }));
      fireEvent.click(await screen.findByText("Descargar fichero AEAT"));
      fireEvent.change(await screen.findByLabelText("Nº de justificante"), { target: { value: "123" } });
      fireEvent.click(screen.getByText("Descargar"));
      expect(await screen.findByText(/debe tener 13 cifras y empezar por 190/)).toBeInTheDocument();
      expect(screen.getByLabelText("Nº de justificante")).toBeInTheDocument();
    } finally {
      vi.unstubAllGlobals();
    }
  });
});

describe("Informes desde el menú (UI-1b)", () => {
  beforeEach(() => {
    get.mockReset();
    get.mockResolvedValue([]);
  });

  it("«Modelos oficiales» (?categoria=fiscal) abre el primero de Fiscal · AEAT", () => {
    render(<MemoryRouter initialEntries={["/informes?categoria=fiscal"]}><ProveedorToast><Informes /></ProveedorToast></MemoryRouter>);
    expect(screen.getByRole("heading", { level: 1, name: "Libro registro de IVA" })).toBeInTheDocument();
  });

  it("?informe= abre ese informe; sin consulta, el primero del catálogo", () => {
    const { unmount } = render(<MemoryRouter initialEntries={["/informes?informe=modelo-303"]}><ProveedorToast><Informes /></ProveedorToast></MemoryRouter>);
    expect(screen.getByRole("heading", { level: 1, name: "Modelo 303 · IVA trimestral" })).toBeInTheDocument();
    unmount();
    montar();
    expect(screen.getByRole("heading", { level: 1, name: "Comisiones de comerciales" })).toBeInTheDocument();
  });
});

describe("Informes del IGIC (Canarias)", () => {
  const responder = (impuestos: unknown[]) => get.mockImplementation((r: string) => {
    if (r === "/impuestos") return Promise.resolve(impuestos);
    if (r.startsWith("/informes/resumen-trimestral")) return Promise.resolve({ modelo303: {}, modelo130: {}, igic: { devengadoBase: 1000, devengadoCuota: 70, deducibleBase: 200, deducibleCuota: 6, resultado: 64 } });
    return Promise.resolve([]);
  });
  beforeEach(() => { get.mockReset(); });

  it("solo salen en una empresa con tipos del IGIC", async () => {
    responder([{ codigo: "IVA21", nombre: "IVA general", porcentaje: 21 }]);
    montar();
    await waitFor(() => expect(get).toHaveBeenCalledWith("/impuestos"));
    expect(screen.queryByText("IGIC trimestral (modelo 420)")).not.toBeInTheDocument();
  });

  it("liquida el trimestre aparte del 303 y pide el libro con su impuesto", async () => {
    responder([{ codigo: "IGIC7", nombre: "IGIC general", porcentaje: 7, clase: "Igic" }]);
    montar();
    fireEvent.click(await screen.findByRole("button", { name: "IGIC trimestral (modelo 420)" }));
    fireEvent.click(screen.getByText("Generar"));
    expect(await screen.findByText("IGIC devengado · cuota")).toBeInTheDocument();
    expect(screen.getByText(/^64,00/)).toBeInTheDocument();
    fireEvent.click(screen.getByRole("button", { name: "Libro registro de IGIC" }));
    fireEvent.click(screen.getByText("Generar"));
    await waitFor(() => expect(get).toHaveBeenCalledWith(expect.stringMatching(/^\/informes\/libro-iva\?impuesto=IGIC&tipo=Repercutido/)));
  });
});

describe("Área del menú de una pantalla", () => {
  it("la que tiene su ruta tal cual va primero", () => {
    expect(areasDeRuta("/informes")[0].clave).toBe("informes");
    expect(areasDeRuta("/informes?categoria=fiscal")[0].clave).toBe("impuestos");
    expect(areasDeRuta("/analisis-ventas?informe=ventas-cliente")[0].clave).toBe("ventas");
    expect(areasDeRuta("/no-existe")).toEqual([]);
  });
});
