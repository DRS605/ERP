import { describe, expect, it } from "vitest";
import { consultaDueno, cuerpoReglas, describirReglas, formularioReglasDe, motivoReglas, ordenDeAplicacion, type HojaPrecios, type PreciosEspecialesDe } from "./preciosEspeciales";

const hoja = (h: Partial<HojaPrecios>): HojaPrecios => ({
  id: "h1", fechaInicio: null, fechaFin: null, notas: null, divisa: "EUR", preciosConIva: false, permiteCambiarPrecio: true, sumaDescuentos: true, vigente: true, precios: [], actualizadoEn: "2026-01-01T00:00:00Z", ...h,
});
const de = (e: Partial<PreciosEspecialesDe>): PreciosEspecialesDe => ({ nombre: "Bar Pepe", tarifaId: null, tarifa: null, delGrupo: null, deLaEmpresa: null, tipoId: null, tipo: null, preciosDeSuTipo: 0, ...e });

describe("reglas de los precios especiales", () => {
  it("sin nada guardado valen siempre, en euros sin IVA, y suman", () => {
    expect(describirReglas(null)).toEqual(["Sin fechas: siempre vigentes", "Precios en EUR sin IVA", "Se acumula al descuento de la tarifa", "El precio se puede cambiar en el documento"]);
  });

  it("dicen sus fechas, su divisa y si se puede tocar el precio", () => {
    expect(describirReglas(hoja({ fechaInicio: "2026-01-01", fechaFin: "2026-12-31", divisa: "USD", preciosConIva: true, sumaDescuentos: false, permiteCambiarPrecio: false })))
      .toEqual(["01/01/2026 – 31/12/2026", "Precios en USD con IVA", "Sustituye al descuento de la tarifa", "El precio no se puede cambiar en el documento"]);
  });

  it("avisan si hoy no se aplican", () => {
    expect(motivoReglas(null, "2026-06-01")).toBe("");
    expect(motivoReglas(hoja({}), "2026-06-01")).toBe("");
    expect(motivoReglas(hoja({ vigente: false, fechaInicio: "2026-07-01" }), "2026-06-01")).toBe("Desde el 01/07/2026");
    expect(motivoReglas(hoja({ vigente: false, fechaFin: "2026-05-01" }), "2026-06-01")).toBe("Terminados");
  });

  it("se envían con su dueño y las fechas en orden", () => {
    const f = { ...formularioReglasDe(null), fechaInicio: "2026-02-01", notas: " Contrato 12 " };
    expect(cuerpoReglas(f, { clienteId: "c1" }, true)).toEqual({
      clienteId: "c1", soloEmpresa: true, fechaInicio: "2026-02-01", fechaFin: null, notas: "Contrato 12", divisa: "EUR", preciosConIva: false, permiteCambiarPrecio: true, sumaDescuentos: true,
    });
    expect(() => cuerpoReglas({ ...f, fechaFin: "2026-01-01" }, { clienteId: "c1" }, false)).toThrow("no puede ser anterior");
  });
});

it("qué va antes que qué", () => {
  expect(ordenDeAplicacion(de({}), { clienteId: "c1" })).toBe("Prevalecen sobre el precio de la ficha del artículo.");
  expect(ordenDeAplicacion(de({ tarifa: "Mayorista", tipo: "Horeca", preciosDeSuTipo: 3 }), { clienteId: "c1" })).toBe("Prevalecen sobre los de su tipo, Horeca (3), y la tarifa Mayorista.");
  expect(ordenDeAplicacion(de({}), { tipoClienteId: "t1" })).toContain("Los precios propios del cliente tienen prioridad");
  expect(consultaDueno({ clienteId: "c1" })).toBe("clienteId=c1");
  expect(consultaDueno({ tipoClienteId: "t1" })).toBe("tipoClienteId=t1");
});
