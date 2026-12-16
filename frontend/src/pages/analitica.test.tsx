import { describe, it, expect, vi, beforeEach } from "vitest";
import { render, screen, fireEvent, waitFor } from "@testing-library/react";
import { ProveedorToast } from "../lib/toast";

const { get, post, put, del } = vi.hoisted(() => ({ get: vi.fn(), post: vi.fn(), put: vi.fn(), del: vi.fn() }));
vi.mock("../lib/cliente", () => ({ api: { get, post, put, del } }));

import { Analisis } from "./Analisis";
import { ObjetivosVenta } from "./ObjetivosVenta";

function montar(C: () => React.JSX.Element) {
  return render(<ProveedorToast><C /></ProveedorToast>);
}

describe("Analítica: análisis por centro y objetivos de venta", () => {
  beforeEach(() => { get.mockReset(); put.mockReset(); });

  it("Análisis muestra el resultado por centro y cambia a presupuesto vs real", async () => {
    get.mockImplementation((r: string) => {
      if (r === "/analitica/resultado-por-centro") return Promise.resolve({ desde: null, hasta: null, totalIngresos: 10000, totalGastos: 6000, totalResultado: 4000, filas: [{ centroCosteId: "c1", codigo: "CC1", nombre: "Comercial", ingresos: 10000, gastos: 6000, resultado: 4000 }] });
      if (r.startsWith("/analitica/presupuesto-vs-real")) return Promise.resolve({ ejercicio: 2026, totalPresupuesto: 8000, totalReal: 6000, totalDesviacion: 2000, filas: [{ centroCosteId: "c1", codigo: "CC1", nombre: "Comercial", presupuesto: 8000, real: 6000, desviacion: 2000, desviacionPct: 25 }] });
      return Promise.resolve([]);
    });
    montar(Analisis);
    expect(await screen.findByText(/CC1 · Comercial/)).toBeInTheDocument();
    fireEvent.click(screen.getByText("Presupuesto vs real"));
    expect(await screen.findByText("25.0 %")).toBeInTheDocument();
  });

  it("Objetivos de venta muestra cumplimiento y fija un objetivo", async () => {
    get.mockImplementation((r: string) => {
      if (r.startsWith("/analitica/cumplimiento-ventas")) return Promise.resolve({ ejercicio: 2026, comercialId: null, totalObjetivo: 120000, totalReal: 90000, desviacion: -30000, cumplimiento: 75, meses: [{ mes: 1, objetivo: 10000, real: 8000, desviacion: -2000, cumplimiento: 80 }] });
      if (r === "/comerciales") return Promise.resolve([{ id: "co1", nombre: "Pérez" }]);
      return Promise.resolve([]);
    });
    put.mockResolvedValue({});
    montar(ObjetivosVenta);
    expect(await screen.findByText("Objetivo anual")).toBeInTheDocument();
    expect(screen.getByText("Enero")).toBeInTheDocument();
    fireEvent.click(screen.getByText("Fijar objetivo"));
    fireEvent.change(await screen.findByLabelText("Importe (€)"), { target: { value: "15000" } });
    fireEvent.click(screen.getByText("Guardar"));
    await waitFor(() => expect(put).toHaveBeenCalledWith("/analitica/objetivos", expect.objectContaining({ importe: 15000, mes: 1 })));
  });
});
