import { describe, it, expect, vi, beforeEach } from "vitest";
import { render, screen, fireEvent, waitFor } from "@testing-library/react";
import { ProveedorToast } from "../lib/toast";
import { formatearCelda, totalesInforme, filasTexto, type ColumnaInforme } from "../components/ReportGrid";
import { eur, cantidad } from "../lib/format";

const { get, post, put, del } = vi.hoisted(() => ({ get: vi.fn(), post: vi.fn(), put: vi.fn(), del: vi.fn() }));
vi.mock("../lib/cliente", () => ({ api: { get, post, put, del } }));

import { Informes } from "./Informes";
import { MemoryRouter } from "react-router-dom";

function montar() {
  return render(<ProveedorToast><Informes /></ProveedorToast>);
}

describe("ReportGrid helpers", () => {
  it("formatea moneda, número, porcentaje y fecha", () => {
    expect(formatearCelda(1234.5, "moneda")).toBe(eur(1234.5));
    expect(formatearCelda(2, "numero")).toBe(cantidad(2));
    expect(formatearCelda(12.34, "porcentaje")).toBe("12.3 %");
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

  it("genera el informe de ventas por cliente y muestra totales", async () => {
    get.mockImplementation((r: string) => {
      if (r === "/clientes") return Promise.resolve([{ id: "c1", nombre: "ACME" }]);
      if (r === "/proveedores") return Promise.resolve([]);
      if (r.startsWith("/informes/vistas")) return Promise.resolve([]);
      if (r.startsWith("/informes/ventas-cliente")) return Promise.resolve({ desde: "2026-01-01", hasta: "2026-12-31", total: 1210, clientes: [
        { clienteId: "c1", cliente: "ACME", numFacturas: 3, base: 826.45, cuota: 173.55, total: 1000 },
        { clienteId: "c2", cliente: "OTRO SL", numFacturas: 1, base: 173.55, cuota: 36.45, total: 210 },
      ] });
      return Promise.resolve([]);
    });
    montar();
    fireEvent.click(screen.getByText("Generar"));
    expect(await screen.findByText("ACME")).toBeInTheDocument();
    expect(screen.getByText("OTRO SL")).toBeInTheDocument();
    // fila de totales: suma de la columna "total" = 1210
    expect(screen.getByText(/1\.210,00/)).toBeInTheDocument();
  });

  it("cambia de informe en la barra lateral y guarda una vista", async () => {
    get.mockImplementation((r: string) => {
      if (r === "/clientes" || r === "/proveedores") return Promise.resolve([]);
      if (r.startsWith("/informes/vistas")) return Promise.resolve([]);
      if (r.startsWith("/informes/aging-cartera")) return Promise.resolve({ aLaFecha: "2026-12-17", totalPendiente: 500, tramos: [{ tramo: "Por vencer", numDocumentos: 2, importe: 500 }] });
      return Promise.resolve([]);
    });
    post.mockResolvedValue({});
    montar();
    fireEvent.click(screen.getByText("Aging de cartera"));
    fireEvent.click(screen.getByText("Generar"));
    expect(await screen.findByText("Por vencer")).toBeInTheDocument();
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
    fireEvent.click(screen.getByText("Modelo 303 · IVA trimestral"));
    fireEvent.click(screen.getByText("Generar"));
    expect(await screen.findByText("Resultado modelo 303")).toBeInTheDocument();
    expect(screen.getByText("IVA devengado · cuota")).toBeInTheDocument();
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
    fireEvent.click(screen.getByText(/Modelo 347/));
    fireEvent.click(screen.getByText("Generar"));
    expect(await screen.findByText("Gran Cliente SL")).toBeInTheDocument();
    expect(get).toHaveBeenCalledWith(expect.stringMatching(/^\/informes\/declaracion-anual\?anio=\d{4}$/));
    expect(screen.getByText("46")).toBeInTheDocument();
    expect(screen.getByText(/2 documentos con retención de IRPF quedan fuera/)).toBeInTheDocument();
    expect(screen.getByText(/1 documento con un tercero de fuera de España queda fuera/)).toBeInTheDocument();
    expect(screen.getByText(/3 documentos de terceros marcados «Excluir del modelo 347» en su ficha quedan fuera/)).toBeInTheDocument();
    expect(screen.getByText(/1 tercero sin provincia \(Taller sin ficha\)/)).toBeInTheDocument();
  });

  it("Modelo 349 avisa de los operadores con base negativa", async () => {
    get.mockImplementation((r: string) => {
      if (r === "/clientes" || r === "/proveedores") return Promise.resolve([]);
      if (r.startsWith("/informes/vistas")) return Promise.resolve([]);
      if (r.startsWith("/informes/modelo-349")) return Promise.resolve({ anio: 2026, trimestre: 1, periodo: "1T", baseTotal: 900,
        operadores: [{ clave: "E", nifIva: "IT22222222222", nombre: "Vendite SRL", baseImponible: 900 }],
        rectificaciones: [{ clave: "E", nifIva: "DE111111111", nombre: "Abono GmbH", baseImponible: -250 }] });
      return Promise.resolve([]);
    });
    montar();
    fireEvent.click(screen.getByText(/Modelo 349/));
    fireEvent.click(screen.getByText("Generar"));
    expect(await screen.findByText("Vendite SRL")).toBeInTheDocument();
    expect(screen.getByText(/1 operador tiene base negativa en el trimestre \(Abono GmbH DE111111111\)/)).toBeInTheDocument();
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
      fireEvent.click(screen.getByText(/Modelo 347/));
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
      fireEvent.click(screen.getByText(/Modelo 190/));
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

  it("?informe= abre ese informe; sin consulta, el de ventas por cliente", () => {
    const { unmount } = render(<MemoryRouter initialEntries={["/informes?informe=modelo-303"]}><ProveedorToast><Informes /></ProveedorToast></MemoryRouter>);
    expect(screen.getByRole("heading", { level: 1, name: "Modelo 303 · IVA trimestral" })).toBeInTheDocument();
    unmount();
    montar();
    expect(screen.getByRole("heading", { level: 1, name: "Ventas por cliente" })).toBeInTheDocument();
  });
});
