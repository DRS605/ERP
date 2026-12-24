// V2d2: la moneda de un documento de venta, con su cambio, sus precios y sus cargos.
import { describe, expect, it, vi } from "vitest";
import { act, renderHook, waitFor } from "@testing-library/react";

const { get, aviso } = vi.hoisted(() => ({ get: vi.fn(), aviso: vi.fn() }));
vi.mock("./cliente", () => ({ api: { get } }));
vi.mock("./toast", () => ({ useToast: () => aviso }));

import type { CargoEscrito } from "./cargosVenta";
import type { LineaEnAlbaran } from "./lineasAlbaran";
import {
  cargosEnOtraMoneda, cuerpoMoneda, DEL_DIA, dineroEn, enLaDeSusDocumentos, importeEn, lineasEnOtraMoneda, monedaDe, monedaDeOrigen, monedaEscrita, monedaParaCalcular, otraMoneda, textoMoneda, useCambioDeDivisa, useMonedaDeVenta,
  type MonedaDeVenta,
} from "./moneda";

const liso = (t: string) => t.replace(/\u00a0/g, " ");
const linea = (mas: Partial<LineaEnAlbaran>) => ({ clave: "1", descripcion: "Naranja", precioUnitario: 10, ...mas }) as LineaEnAlbaran;
const cargo = (mas: Partial<CargoEscrito>) => ({ clave: "c", concepto: "Portes", valor: "20", calculo: "Importe", ...mas }) as CargoEscrito;
const cambio = (porEuro: number, fecha = "2026-12-20") => ({ divisa: "USD", fecha, tasaEur: 1 / porEuro, porEuro });

describe("La moneda de un documento", () => {
  it("se escribe y se manda con el cambio solo si se ha acordado", () => {
    expect(monedaEscrita({})).toEqual({ divisa: "EUR", cambio: "" });
    expect(monedaEscrita({ divisa: "USD", cambio: 1.1 })).toEqual({ divisa: "USD", cambio: "" });
    expect(monedaEscrita({ divisa: "USD", cambio: 1.1, cambioPactado: true })).toEqual({ divisa: "USD", cambio: "1.1" });
    expect(cuerpoMoneda({ divisa: "", cambio: "" })).toEqual({ divisa: "EUR", cambio: null });
    expect(cuerpoMoneda({ divisa: "EUR", cambio: "3" })).toEqual({ divisa: "EUR", cambio: null });
    expect(cuerpoMoneda({ divisa: "USD", cambio: "" })).toEqual({ divisa: "USD", cambio: null });
    expect(cuerpoMoneda({ divisa: "USD", cambio: DEL_DIA })).toEqual({ divisa: "USD", cambio: 0 });
    expect(cuerpoMoneda({ divisa: "USD", cambio: "1.2" })).toEqual({ divisa: "USD", cambio: 1.2 });
    expect(monedaParaCalcular(monedaDe({}))).toEqual({});
    expect(monedaParaCalcular(monedaDe({ divisa: "USD", cambio: 1.1 }))).toEqual({ divisa: "USD", cambio: 1.1 });
  });

  it("dice en cuál está, a qué cambio y cómo se escriben sus importes", () => {
    expect(textoMoneda({})).toBe("");
    expect(liso(textoMoneda({ divisa: "USD", cambio: 1.085 }))).toBe("USD · 1 € = 1,0850 USD");
    expect(liso(textoMoneda({ divisa: "USD", cambio: 1.085, cambioPactado: true }))).toBe("USD · 1 € = 1,0850 USD, acordado con el cliente");
    expect([importeEn(undefined), importeEn("GBP")]).toEqual(["Importe", "Importe, GBP"]);
    expect([liso(dineroEn("USD").dinero(1234.5)), liso(dineroEn(null).dinero(1234.5))]).toEqual(["1.234,50 USD", "1.234,50 €"]);
  });

  it("al pasar a otra se convierten los precios puestos a mano y los cargos, y no lo que sigue a la tarifa ni los tantos por ciento", () => {
    const [deTarifa, aMano, deOrigen] = lineasEnOtraMoneda([linea({}), linea({ aMano: true, precioUnitario: 3.33333 }), linea({ aMano: true, origen: { id: "q1" } as never })], 1.1);
    expect([deTarifa.precioUnitario, aMano.precioUnitario, deOrigen.precioUnitario]).toEqual([10, 3.6667, 10]);
    expect(cargosEnOtraMoneda([cargo({}), cargo({ calculo: "PorKilo", valor: "0.0333" }), cargo({ calculo: "Porcentaje", valor: "5" }), cargo({ valor: "" })], 1.1).map((c) => c.valor)).toEqual(["22", "0.0366", "5", ""]);
  });

  it("la de lo que se recupera manda, con su cambio si es el mismo en todo y está acordado", () => {
    expect(monedaDeOrigen([])).toBeNull();
    expect(monedaDeOrigen([{}])).toEqual({ divisa: "EUR", cambio: "", obligada: true });
    expect(monedaDeOrigen([{ divisa: "USD", cambio: 1.1, cambioPactado: true }, { divisa: "USD", cambio: 1.1, cambioPactado: true }])).toEqual({ divisa: "USD", cambio: "1.1", obligada: true });
    expect(monedaDeOrigen([{ divisa: "USD", cambio: 1.1, cambioPactado: true }, { divisa: "USD", cambio: 1.2, cambioPactado: true }])).toEqual({ divisa: "USD", cambio: "", obligada: true });
    expect(otraMoneda({ divisa: "USD" }, undefined)).toBe("");
    expect(otraMoneda({ divisa: "USD" }, "USD")).toBe("");
    expect(otraMoneda({}, "USD")).toBe("Está en euros, y lo que ya se ha recuperado, en USD: no se pueden juntar.");

    const cambiarDivisa = vi.fn(() => Promise.resolve()), poner = vi.fn();
    const docs = [{ id: "q1", divisa: "USD", cambio: 1.1, cambioPactado: true }, { id: "q2" }] as never;
    enLaDeSusDocumentos(docs, [linea({ origen: { id: "q1" } as never })], { form: { divisa: "EUR", cambio: "" }, poner, cambiarDivisa });
    expect(cambiarDivisa).toHaveBeenCalledWith("USD", "1.1");
    // Ya está en la suya: solo falta el cambio, si no se ha escrito otro.
    enLaDeSusDocumentos(docs, [linea({ origen: { id: "q1" } as never })], { form: { divisa: "USD", cambio: "" }, poner, cambiarDivisa });
    expect(poner.mock.calls).toEqual([[{ cambio: "1.1" }]]);
    enLaDeSusDocumentos(docs, [linea({ origen: { id: "q1" } as never })], { form: { divisa: "USD", cambio: "1.3" }, poner, cambiarDivisa });
    expect([poner.mock.calls.length, cambiarDivisa.mock.calls.length]).toEqual([1, 1]);
  });
});

describe("El cambio que se le aplica", () => {
  it("es el acordado; si no, el que ya tenía; y si no, el del día", async () => {
    get.mockImplementation((r: string) => Promise.resolve(r.includes("fecha=2026-12-24") ? cambio(1.1) : null));
    const { result, rerender } = renderHook(({ m, f, g }) => useMonedaDeVenta(m, f, g), { initialProps: { m: { divisa: "EUR", cambio: "" }, f: "2026-12-24", g: undefined as { divisa: string; cambio: number; fecha: string } | undefined } });
    expect(result.current).toMatchObject({ divisa: "EUR", aplicado: 1, euro: true });
    expect(get).not.toHaveBeenCalled();

    rerender({ m: { divisa: "USD", cambio: "" }, f: "2026-12-24", g: undefined });
    expect(result.current).toMatchObject({ aplicado: null, delDia: undefined });
    await waitFor(() => expect(result.current).toMatchObject({ aplicado: 1.1, acordado: false }));
    expect(get).toHaveBeenLastCalledWith("/divisas/USD/cambio?fecha=2026-12-24");
    rerender({ m: { divisa: "USD", cambio: "1.25" }, f: "2026-12-24", g: undefined });
    expect(result.current).toMatchObject({ aplicado: 1.25, acordado: true });

    // Guardado con el de otro día: sigue siendo el suyo mientras no se cambie su fecha ni se pida el del día.
    const g = { divisa: "USD", cambio: 1.08, fecha: "2026-12-24" };
    rerender({ m: { divisa: "USD", cambio: "" }, f: "2026-12-24", g });
    expect(result.current.aplicado).toBe(1.08);
    rerender({ m: { divisa: "USD", cambio: DEL_DIA }, f: "2026-12-24", g });
    expect(result.current.aplicado).toBe(1.1);

    // Un día sin ninguno.
    rerender({ m: { divisa: "USD", cambio: "" }, f: "2026-01-01", g });
    await waitFor(() => expect(result.current.delDia).toBeNull());
    expect(result.current.aplicado).toBeNull();
  });

  it("cambiar la moneda convierte lo escrito, o avisa de que hay que revisarlo si no hay con qué", async () => {
    get.mockImplementation((r: string) => Promise.resolve(r.includes("USD") ? cambio(1.1) : null));
    aviso.mockReset();
    const poner = vi.fn(), setLineas = vi.fn(), cambiar = vi.fn();
    const enEuros = { divisa: "EUR", aplicado: 1 } as MonedaDeVenta;
    const pasar = async (divisa: string, lineas: LineaEnAlbaran[], lista: CargoEscrito[], moneda = enEuros) => {
      const { result } = renderHook(() => useCambioDeDivisa({ form: { lineas }, poner, setLineas, cargos: { lista, cambiar }, moneda, fecha: "2026-12-24" }));
      await act(() => result.current(divisa));
    };

    // Sin nada escrito no hay nada que convertir ni que decir.
    await pasar("USD", [linea({})], []);
    expect(poner).toHaveBeenLastCalledWith({ divisa: "USD", cambio: DEL_DIA });
    expect([setLineas.mock.calls.length, aviso.mock.calls.length]).toEqual([0, 0]);

    await pasar("USD", [linea({ aMano: true })], [cargo({})]);
    expect(setLineas.mock.calls[0][0]([linea({ aMano: true })])[0].precioUnitario).toBe(11);
    expect(cambiar.mock.calls[0][0]([cargo({})])[0].valor).toBe("22");
    expect(aviso).toHaveBeenLastCalledWith("Los precios que ya tenía se han pasado a USD.");

    await pasar("MXN", [linea({ aMano: true })], []);
    expect(poner).toHaveBeenLastCalledWith({ divisa: "MXN", cambio: DEL_DIA });
    expect(setLineas).toHaveBeenCalledTimes(1);
    expect(aviso).toHaveBeenLastCalledWith("Los precios que ya tenía se quedan como estaban, ahora en MXN: revísalos.", "err");

    await pasar("EUR", [linea({ aMano: true, precioUnitario: 22 })], [], { divisa: "USD", aplicado: 1.1 } as MonedaDeVenta);
    expect(poner).toHaveBeenLastCalledWith({ divisa: "EUR", cambio: "" });
    expect(setLineas.mock.calls[1][0]([linea({ aMano: true, precioUnitario: 22 })])[0].precioUnitario).toBe(20);
  });
});
