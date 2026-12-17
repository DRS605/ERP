import { describe, it, expect, vi, beforeEach } from "vitest";
import { render, screen, fireEvent, waitFor } from "@testing-library/react";
import { ProveedorToast } from "../lib/toast";
import { formatearCelda, totalesInforme, filasTexto, type ColumnaInforme } from "../components/ReportGrid";
import { eur, cantidad } from "../lib/format";

const { get, post, put, del } = vi.hoisted(() => ({ get: vi.fn(), post: vi.fn(), put: vi.fn(), del: vi.fn() }));
vi.mock("../lib/cliente", () => ({ api: { get, post, put, del } }));

import { Informes } from "./Informes";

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

  it("Modelo 347 (sólo fichero) ofrece descargar sin rejilla", async () => {
    get.mockImplementation((r: string) => Promise.resolve(r === "/clientes" || r === "/proveedores" ? [] : []));
    montar();
    fireEvent.click(screen.getByText(/Modelo 347/));
    expect(await screen.findByText("Descargar fichero AEAT")).toBeInTheDocument();
    expect(screen.queryByText("Generar")).not.toBeInTheDocument();
  });
});
