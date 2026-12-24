import { describe, it, expect, vi, beforeEach } from "vitest";
import { render, screen, fireEvent, waitFor, within } from "@testing-library/react";
import { ProveedorToast } from "../lib/toast";

const { get, post } = vi.hoisted(() => ({ get: vi.fn(), post: vi.fn() }));
vi.mock("../lib/cliente", () => ({ api: { get, post } }));
const permiso = vi.hoisted(() => ({ gestionar: true }));
vi.mock("../lib/sesion", () => ({ sesion: { tienePermiso: (p: string) => permiso.gestionar || p === "contabilidad.leer", empresa: null } }));

import { finDeMesAnterior, type PrevisionExistencias, type Regularizacion } from "../lib/existencias";
import { RegularizacionExistencias } from "./RegularizacionExistencias";

const linea = (cuenta: string, nombre: string, cuentaVariacion: string, inicial: number, calculado: number, articulos: number) =>
  ({ cuenta, nombre, cuentaVariacion, nombreVariacion: "Variación", inicial, calculado, final: calculado, articulos });
const PREVISION: PrevisionExistencias = {
  fecha: "2026-11-30", metodo: "Pmp", inicial: 1000, final: 1550, impedimento: null, avisos: ["1 artículo sin coste: vale 0 (Muestra)."],
  lineas: [linea("300", "Mercaderías A", "610", 1000, 1400, 2), linea("350", "Productos terminados A", "712", 0, 150, 1)],
  articulos: [
    { productoId: "p1", referencia: "ART-1", nombre: "Miel", cantidad: 700, costeUnitario: 2, valor: 1400, cuenta: "300" },
    { productoId: "p2", referencia: null, nombre: "Muestra", cantidad: 3, costeUnitario: 0, valor: 0, cuenta: "300" },
    { productoId: "p3", referencia: "ART-3", nombre: "Mermelada", cantidad: 50, costeUnitario: 3, valor: 150, cuenta: "350" },
  ],
};
const regularizacion = (id: string, fecha: string, estado: "Contabilizada" | "Anulada" = "Contabilizada"): Regularizacion =>
  ({ id, fecha, metodo: "Pmp", inicial: 0, final: 1000, estado, asientoNumero: 12, anulacionNumero: estado === "Anulada" ? 15 : null });

let prevision: PrevisionExistencias;
let historico: Regularizacion[];
const contabilizado = vi.fn();
const montar = () => render(<ProveedorToast><RegularizacionExistencias onContabilizado={contabilizado} /></ProveedorToast>);

describe("Regularización de existencias", () => {
  beforeEach(() => {
    permiso.gestionar = true;
    prevision = PREVISION;
    historico = [];
    get.mockReset().mockImplementation((ruta: string) => {
      if (ruta === "/contabilidad/existencias/regularizaciones") return Promise.resolve(historico);
      if (ruta.startsWith("/contabilidad/existencias/regularizaciones/")) {
        return Promise.resolve({ regularizacion: historico.find((r) => ruta.endsWith(r.id)), lineas: PREVISION.lineas, articulos: PREVISION.articulos });
      }
      return Promise.resolve(prevision);
    });
    post.mockReset().mockResolvedValue({ regularizacion: { ...regularizacion("r9", "2026-11-30"), asientoNumero: 40 }, lineas: [], articulos: [] });
    contabilizado.mockReset();
    vi.spyOn(window, "confirm").mockReturnValue(true);
  });

  it("propone el fin del mes anterior", () => {
    expect(finDeMesAnterior("2026-12-21")).toBe("2026-11-30");
    expect(finDeMesAnterior("2027-01-05")).toBe("2026-12-31");
  });

  it("compara cada cuenta con los libros y enseña sus artículos", async () => {
    montar();
    const tabla = await screen.findByRole("table", { name: "Existencias por cuenta" });
    const filas = within(tabla).getAllByRole("row");
    expect(filas[1]).toHaveTextContent(/300 Mercaderías A610.*1\.000,00.*1\.400,00.*400,00/);
    expect(filas[3]).toHaveTextContent(/Total1\.000,00.*1\.550,00.*1\.550,00.*550,00/);
    expect(screen.getByText("1 artículo sin coste: vale 0 (Muestra).")).toBeInTheDocument();

    fireEvent.click(within(filas[1]).getByRole("button", { name: "Ver 2 artículos" }));
    const articulos = screen.getByRole("table", { name: "Artículos de la cuenta 300" });
    expect(within(articulos).getByText("Miel")).toBeInTheDocument();
    expect(within(articulos).getByText("Sin coste")).toBeInTheDocument();
    expect(within(articulos).queryByText("Mermelada")).toBeNull();
  });

  it("contabiliza con lo que se cambia a mano y vuelve a calcular", async () => {
    montar();
    fireEvent.change(await screen.findByLabelText("Saldo final de la cuenta 350"), { target: { value: "120.5" } });
    fireEvent.click(screen.getByRole("button", { name: "+ Otra cuenta" }));
    fireEvent.change(screen.getByLabelText("Cuenta de existencias"), { target: { value: "600" } });
    fireEvent.change(screen.getByLabelText("Saldo final de la cuenta 600"), { target: { value: "80" } });
    fireEvent.click(screen.getByRole("button", { name: "Contabilizar" }));
    expect(await screen.findByText(/«600» no es una cuenta de existencias/)).toBeInTheDocument();
    expect(post).not.toHaveBeenCalled();

    fireEvent.change(screen.getByLabelText("Cuenta de existencias"), { target: { value: "321" } });
    expect(screen.getByText("612")).toBeInTheDocument();
    fireEvent.click(screen.getByRole("button", { name: "Contabilizar" }));
    await waitFor(() => expect(post).toHaveBeenCalledWith("/contabilidad/existencias", {
      fecha: finDeMesAnterior(), ajustes: [{ cuenta: "350", final: 120.5 }, { cuenta: "321", final: 80 }],
    }));
    expect(await screen.findByText("Existencias regularizadas en el asiento 40.")).toBeInTheDocument();
    expect(contabilizado).toHaveBeenCalled();
    await waitFor(() => expect(get.mock.calls.filter(([r]) => r.startsWith("/contabilidad/existencias?")).length).toBe(2));
  });

  it("dice por qué no se puede contabilizar y al cambiar la fecha vuelve a mirar", async () => {
    prevision = { ...PREVISION, impedimento: "El ejercicio 2025 está cerrado; no admite nuevos asientos." };
    montar();
    expect(await screen.findByText(/El ejercicio 2025 está cerrado/)).toBeInTheDocument();
    expect(screen.getByRole("button", { name: "Contabilizar" })).toBeDisabled();
    expect(screen.queryByLabelText("Saldo final de la cuenta 300")).toBeNull();

    prevision = PREVISION;
    fireEvent.change(screen.getByLabelText("Existencias a"), { target: { value: "2026-10-31" } });
    expect(await screen.findByLabelText("Saldo final de la cuenta 300")).toHaveValue(1400);
    expect(get).toHaveBeenCalledWith("/contabilidad/existencias?fecha=2026-10-31");
  });

  it("solo deja anular la última que sigue contabilizada", async () => {
    historico = [regularizacion("r3", "2026-10-31", "Anulada"), regularizacion("r2", "2026-09-30"), regularizacion("r1", "2026-06-30")];
    post.mockResolvedValue({ regularizacion: { ...historico[1], estado: "Anulada", anulacionNumero: 41 }, lineas: [], articulos: [] });
    montar();
    expect(await screen.findByText("Anulada (asiento 15)")).toBeInTheDocument();
    fireEvent.click(screen.getByText("30/06/2026"));
    expect(await screen.findByRole("table", { name: "Existencias regularizadas" })).toBeInTheDocument();
    expect(screen.queryByRole("button", { name: "Anular" })).toBeNull();
    fireEvent.click(screen.getByRole("button", { name: "Cerrar" }));

    fireEvent.click(screen.getByText("30/09/2026"));
    fireEvent.click(await screen.findByRole("button", { name: "Anular" }));
    await waitFor(() => expect(post).toHaveBeenCalledWith("/contabilidad/existencias/regularizaciones/r2/anular", {}));
    expect(await screen.findByText("Regularización a 30/09/2026 anulada con el asiento 41.")).toBeInTheDocument();
  });

  it("quien solo lee ve la valoración sin poder contabilizar", async () => {
    permiso.gestionar = false;
    montar();
    expect(await screen.findByRole("table", { name: "Existencias por cuenta" })).toBeInTheDocument();
    expect(screen.queryByRole("button", { name: "Contabilizar" })).toBeNull();
    expect(screen.queryByLabelText("Saldo final de la cuenta 300")).toBeNull();
  });
});
