import { describe, it, expect, vi, beforeEach } from "vitest";
import { render, screen, fireEvent, waitFor, within } from "@testing-library/react";
import { ProveedorToast } from "../lib/toast";

const { get, post, put, del } = vi.hoisted(() => ({ get: vi.fn(), post: vi.fn(), put: vi.fn(), del: vi.fn() }));
vi.mock("../lib/cliente", () => ({ api: { get, post, put, del } }));

import { FormasPago, siguienteCodigo } from "./FormasPago";
import { cuerpoForma, formularioDe, sumaTramos, tramosDesdePlazos } from "./FichaFormaPago";
import type { FormaPago } from "../lib/formasPago";

// T7a: formas de pago completas (código, medio, uso, fin de mes, porcentaje por plazo y prueba de vencimientos).

const base = {
  generaVencimiento: true, diasVencimiento: 30, numeroPlazos: 1, diasEntrePlazos: 0, diaPagoFijo: null, finDeMes: false, tramos: [],
  registrarPagoAutomatico: false, activo: true,
};
const FORMAS: FormaPago[] = [
  { ...base, id: "f1", codigo: "01", nombre: "Recibo 30 días", medio: "Domiciliacion", uso: "Cobros", resumenPlazos: "30 días" },
  { ...base, id: "f2", codigo: "02", nombre: "Confirming 90", medio: "Confirming", uso: "Pagos", diasVencimiento: 90, resumenPlazos: "90 días" },
  {
    ...base, id: "f3", codigo: "03", nombre: "Anticipo 30 %", medio: "Transferencia", uso: "Ambos", diasVencimiento: 0, numeroPlazos: 2,
    tramos: [{ dias: 0, porcentaje: 30 }, { dias: 60, porcentaje: 70 }], resumenPlazos: "30 % a 0 d · 70 % a 60 d",
  },
  { ...base, id: "f4", codigo: "CHQ", nombre: "Cheque antiguo", medio: "Cheque", uso: "Pagos", activo: false, resumenPlazos: "30 días" },
];

const montar = () => render(<ProveedorToast><FormasPago /></ProveedorToast>);
const filas = () => screen.getAllByRole("row").slice(1).map((r) => r.textContent ?? "");
const simulacion = (vencimientos: { numero: number; fecha: string; importe: number; porcentaje: number }[], resumenPlazos = "") => Promise.resolve({ resumenPlazos, vencimientos });

describe("Formas de pago: lista", () => {
  beforeEach(() => {
    get.mockReset(); post.mockReset(); put.mockReset(); del.mockReset();
    get.mockImplementation((ruta: string) => (ruta === "/formas-pago?inactivas=true" ? Promise.resolve(FORMAS) : Promise.reject(new Error("404"))));
    post.mockImplementation(() => simulacion([]));
  });

  it("lista código, medio, uso y vencimientos, y filtra por uso; las inactivas, a petición", async () => {
    montar();
    expect(await screen.findByText("Recibo 30 días")).toBeInTheDocument();
    expect(filas()).toHaveLength(3);
    expect(filas()[0]).toContain("01");
    expect(filas()[0]).toContain("Recibo domiciliado");
    expect(filas()[2]).toContain("30 % a 0 d · 70 % a 60 d");
    expect(screen.queryByText("Cheque antiguo")).not.toBeInTheDocument();

    fireEvent.click(screen.getByRole("button", { name: /De pago/ }));
    expect(filas().map((f) => f.slice(0, 2))).toEqual(["02", "03"]);
    fireEvent.click(screen.getByRole("button", { name: /De cobro/ }));
    expect(filas().map((f) => f.slice(0, 2))).toEqual(["01", "03"]);

    fireEvent.click(screen.getByRole("button", { name: /Todas/ }));
    fireEvent.click(screen.getByRole("button", { name: /Incluir inactivas/ }));
    expect(screen.getByText("Cheque antiguo")).toBeInTheDocument();
    expect(screen.getByText("Inactiva")).toBeInTheDocument();
  });

  it("el alta propone el código siguiente y guarda medio, uso y porcentajes por plazo", async () => {
    post.mockImplementation((ruta: string, cuerpo: Record<string, unknown>) => {
      if (ruta === "/formas-pago/simulacion") {
        return simulacion([
          { numero: 1, fecha: "2026-12-20", importe: 500, porcentaje: 50 },
          { numero: 2, fecha: "2027-01-19", importe: 500, porcentaje: 50 },
        ], "50 % a 30 d · 50 % a 60 d");
      }
      return Promise.resolve({ ...FORMAS[0], ...cuerpo, id: "nueva", codigo: "04" });
    });
    montar();
    fireEvent.click(await screen.findByRole("button", { name: "+ Nueva forma de pago" }));
    const ficha = screen.getByRole("region", { name: "Nueva forma de pago" });
    expect(within(ficha).getByLabelText("Código")).toHaveAttribute("placeholder", "04");
    fireEvent.change(within(ficha).getByLabelText("Nombre"), { target: { value: "Confirming mitad y mitad" } });
    fireEvent.change(within(ficha).getByLabelText("Medio de cobro o pago"), { target: { value: "Confirming" } });
    expect(within(ficha).getByText(/fichero de confirming/)).toBeInTheDocument();
    fireEvent.change(within(ficha).getByLabelText("Uso"), { target: { value: "Pagos" } });

    fireEvent.click(within(ficha).getByRole("tab", { name: "Vencimientos" }));
    fireEvent.click(within(ficha).getByRole("button", { name: "Porcentaje por plazo" }));
    // De «30 días, 1 plazo» salen dos plazos a 30 y 60 días, mitad y mitad.
    expect(within(ficha).getByLabelText("Días del plazo 1")).toHaveValue("30");
    expect(within(ficha).getByLabelText("Días del plazo 2")).toHaveValue("60");
    expect(within(ficha).getByLabelText("Porcentaje del plazo 2")).toHaveValue("50");
    expect(within(ficha).getByText("100 %")).toHaveClass("ok");

    fireEvent.change(within(ficha).getByLabelText("Porcentaje del plazo 2"), { target: { value: "40" } });
    expect(within(ficha).getByText("90 %")).toHaveClass("err");
    fireEvent.change(within(ficha).getByLabelText("Porcentaje del plazo 2"), { target: { value: "50" } });
    fireEvent.click(within(ficha).getByLabelText("Vence a fin de mes"));

    await waitFor(() => expect(within(ficha).getByRole("table", { name: "Simulación de vencimientos" })).toBeInTheDocument());
    const simulaciones = post.mock.calls.filter(([r]) => r === "/formas-pago/simulacion");
    const llamada = simulaciones[simulaciones.length - 1];
    expect(llamada[1]).toMatchObject({ importe: 1000, forma: { finDeMes: true, tramos: [{ dias: 30, porcentaje: 50 }, { dias: 60, porcentaje: 50 }] } });
    expect(within(ficha).getByText("19/01/2027")).toBeInTheDocument();

    fireEvent.click(within(ficha).getByRole("button", { name: "Guardar" }));
    await waitFor(() => expect(post).toHaveBeenCalledWith("/formas-pago", expect.anything()));
    const cuerpo = post.mock.calls.find(([r]) => r === "/formas-pago")![1];
    expect(cuerpo).toMatchObject({
      codigo: null, nombre: "Confirming mitad y mitad", medio: "Confirming", uso: "Pagos", generaVencimiento: true,
      diasVencimiento: 30, numeroPlazos: 2, diasEntrePlazos: 0, finDeMes: true, diaPagoFijo: null,
      tramos: [{ dias: 30, porcentaje: 50 }, { dias: 60, porcentaje: 50 }],
    });
    expect(await screen.findByText(/creada con el código 04/)).toBeInTheDocument();
  });

  it("si la API rechaza los plazos, salta a la pestaña Vencimientos con el motivo", async () => {
    post.mockImplementation((ruta: string) =>
      ruta === "/formas-pago/simulacion" ? simulacion([]) : Promise.reject(new Error("Los porcentajes de los plazos suman 90 %: deben sumar 100 %.")),
    );
    montar();
    fireEvent.click(await screen.findByRole("button", { name: "+ Nueva forma de pago" }));
    const ficha = screen.getByRole("region");
    fireEvent.change(within(ficha).getByLabelText("Nombre"), { target: { value: "Mala" } });
    fireEvent.click(within(ficha).getByRole("button", { name: "Guardar" }));
    expect(await within(ficha).findByRole("alert")).toHaveTextContent("suman 90 %");
    expect(within(ficha).getByRole("tab", { name: "Vencimientos" })).toHaveAttribute("aria-selected", "true");
  });

  it("sin nombre no se guarda y se queda en Datos", async () => {
    montar();
    fireEvent.click(await screen.findByRole("button", { name: "+ Nueva forma de pago" }));
    const ficha = screen.getByRole("region");
    fireEvent.click(within(ficha).getByRole("tab", { name: "Vencimientos" }));
    fireEvent.click(within(ficha).getByRole("button", { name: "Guardar" }));
    expect(await within(ficha).findByRole("alert")).toHaveTextContent("nombre");
    expect(within(ficha).getByRole("tab", { name: "Datos" })).toHaveAttribute("aria-selected", "true");
    expect(post).not.toHaveBeenCalledWith("/formas-pago", expect.anything());
  });

  it("una forma se edita con sus porcentajes, se desactiva y se reactiva", async () => {
    put.mockImplementation((_: string, cuerpo: Record<string, unknown>) => Promise.resolve({ ...FORMAS[3], ...cuerpo }));
    del.mockResolvedValue(undefined);
    vi.spyOn(window, "confirm").mockReturnValue(true);
    montar();
    fireEvent.click(await screen.findByText("Anticipo 30 %"));
    let ficha = screen.getByRole("region", { name: "Anticipo 30 %" });
    fireEvent.click(within(ficha).getByRole("tab", { name: "Vencimientos" }));
    expect(within(ficha).getByRole("button", { name: "Porcentaje por plazo" })).toHaveAttribute("aria-pressed", "true");
    expect(within(ficha).getByLabelText("Porcentaje del plazo 1")).toHaveValue("30");
    fireEvent.click(within(ficha).getByRole("button", { name: "Desactivar" }));
    await waitFor(() => expect(del).toHaveBeenCalledWith("/formas-pago/f3"));
    expect(await screen.findByText(/desactivada/)).toBeInTheDocument();

    fireEvent.click(screen.getByRole("button", { name: /Incluir inactivas/ }));
    fireEvent.click(screen.getByText("Cheque antiguo"));
    ficha = screen.getByRole("region", { name: "Cheque antiguo" });
    fireEvent.click(within(ficha).getByRole("button", { name: "Reactivar" }));
    await waitFor(() => expect(put).toHaveBeenCalledWith("/formas-pago/f4", { activo: true }));
  });
});

describe("Formas de pago: cálculo del formulario", () => {
  it("el siguiente código sigue a los numéricos", () => {
    expect(siguienteCodigo(FORMAS)).toBe("04");
    expect(siguienteCodigo([])).toBe("01");
  });

  it("al pasar a porcentajes, los plazos iguales se reparten y suman 100", () => {
    const f = { ...formularioDe(null), diasVencimiento: "30", numeroPlazos: "3", diasEntrePlazos: "30" };
    const tramos = tramosDesdePlazos(f);
    expect(tramos.map((t) => t.dias)).toEqual(["30", "60", "90"]);
    expect(tramos.map((t) => t.porcentaje)).toEqual(["33,33", "33,33", "33,34"]);
    expect(sumaTramos(tramos)).toBe(100);
  });

  it("el cuerpo de un contado no lleva plazos, fin de mes ni día fijo", () => {
    const f = { ...formularioDe(FORMAS[2]), modo: "contado" as const, finDeMes: true, diaPagoFijo: "10" };
    expect(cuerpoForma(f)).toMatchObject({ generaVencimiento: false, diasVencimiento: 0, numeroPlazos: 1, tramos: [], finDeMes: false, diaPagoFijo: null });
  });

  it("un dato que no es un número se señala en la pestaña Vencimientos", () => {
    const f = { ...formularioDe(null), nombre: "X", diasVencimiento: "treinta" };
    expect(() => cuerpoForma(f)).toThrow(/primer vencimiento/);
    const t = { ...formularioDe(FORMAS[2]), tramos: [{ dias: "0", porcentaje: "30" }, { dias: "60", porcentaje: "x" }] };
    expect(() => cuerpoForma(t)).toThrow(/Plazo 2/);
  });

  it("los porcentajes admiten coma decimal", () => {
    const t = { ...formularioDe(FORMAS[2]), tramos: [{ dias: "0", porcentaje: "33,5" }, { dias: "60", porcentaje: "66,5" }] };
    expect(cuerpoForma(t).tramos).toEqual([{ dias: 0, porcentaje: 33.5 }, { dias: 60, porcentaje: 66.5 }]);
  });
});
