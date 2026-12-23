import { describe, it, expect } from "vitest";
import { totalesLineas, lineasUtiles, codigoIvaEfectivo } from "../components/EditorLineasVenta";
import { ivaDelRegimen } from "../lib/regimenIva";

const IMPUESTOS = [{ codigo: "IVA21", nombre: "IVA general", porcentaje: 21 }];

describe("EditorLineasVenta (cálculo)", () => {
  it("calcula base, IVA y total con descuento", () => {
    const t = totalesLineas([{ productoId: "p1", descripcion: "x", cantidad: 2, precioUnitario: 10, descuento: 10, codigoIva: "IVA21" }], IMPUESTOS);
    // 2 x 10 = 20, −10% = 18 base; IVA 21% = 3,78; total 21,78.
    expect(t.base).toBeCloseTo(18);
    expect(t.iva).toBeCloseTo(3.78);
    expect(t.total).toBeCloseTo(21.78);
  });
  it("redondea línea a línea, como el servidor al guardar", () => {
    const linea = { productoId: "", descripcion: "x", cantidad: 1, precioUnitario: 0.16, descuento: 4, codigoIva: "IVA21" };
    // 0,1536 son 0,15 de base y 0,03 de IVA cada una: 0,18, no 0,19.
    expect(totalesLineas([linea], IMPUESTOS)).toMatchObject({ base: 0.15, iva: 0.03, total: 0.18 });
    expect(totalesLineas([linea, linea, linea], IMPUESTOS)).toMatchObject({ base: 0.45, iva: 0.09, total: 0.54 });
    // 1,005 no es exacto en binario: aun así, la mitad va hacia arriba.
    expect(totalesLineas([{ ...linea, precioUnitario: 1.005, descuento: 0, cantidad: 1 }], IMPUESTOS).base).toBe(1.01);
  });
  it("con régimen especial las líneas sujetas van con el IVA del régimen y las exentas se quedan", () => {
    const impuestos = [...IMPUESTOS, { codigo: "IVA0", nombre: "Exento", porcentaje: 0 }];
    const intra = { codigo: "INTRA", nombre: "Entrega intracomunitaria exenta", porcentaje: 0 };
    expect(codigoIvaEfectivo("IVA21", impuestos, intra)).toBe("INTRA");
    expect(codigoIvaEfectivo("IVA0", impuestos, intra)).toBe("IVA0");
    expect(codigoIvaEfectivo("IVA21", impuestos, null)).toBe("IVA21");
    const t = totalesLineas([{ productoId: "", descripcion: "x", cantidad: 1, precioUnitario: 100, descuento: 0, codigoIva: "IVA21" }], impuestos, intra);
    expect(t.iva).toBe(0);
    expect(t.total).toBe(100);
  });
  it("el IVA del régimen es el estándar de su clase si está activo; si no, el primero activo", () => {
    const tipos = [
      { codigo: "EXP2", nombre: "Exportación 2", porcentaje: 0, clase: "Exportacion", activo: true, repercute: false },
      { codigo: "EXPORT", nombre: "Exportación exenta", porcentaje: 0, clase: "Exportacion", activo: true, repercute: false },
      { codigo: "ISP", nombre: "ISP", porcentaje: 0, clase: "InversionSujetoPasivo", activo: false, repercute: false },
    ];
    expect(ivaDelRegimen("Exportacion", tipos)?.codigo).toBe("EXPORT");
    expect(ivaDelRegimen("Exportacion", tipos.map((t) => (t.codigo === "EXPORT" ? { ...t, activo: false } : t)))?.codigo).toBe("EXP2");
    expect(ivaDelRegimen("InversionSujetoPasivo", tipos)).toBeNull();
    expect(ivaDelRegimen("General", tipos)).toBeNull();
  });
  it("ignora líneas vacías", () => {
    expect(lineasUtiles([{ productoId: "", descripcion: "  ", cantidad: 1, precioUnitario: 0, descuento: 0, codigoIva: "IVA21" }])).toHaveLength(0);
  });
});
