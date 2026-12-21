import { describe, it, expect } from "vitest";
import { conElActual, etiquetaCorta, etiquetaImpuesto, impuestoDeCompra, impuestosDeCompra, impuestosDeVenta, nombreImpuesto, type Impuesto } from "./impuestos";
import { conIvaGeneral, lineaNueva } from "../components/EditorLineasVenta";

const LISTA: Impuesto[] = [
  { codigo: "IGIC7", nombre: "IGIC general (7%)", porcentaje: 7, clase: "Igic" },
  { codigo: "IVA21", nombre: "IVA general", porcentaje: 21, clase: "Ordinario" },
  { codigo: "IVA0", nombre: "Exento", porcentaje: 0, clase: "Exento" },
  { codigo: "CAJA21", nombre: "Criterio de caja (21%)", porcentaje: 21, clase: "CriterioCaja" },
  { codigo: "IMPORT21", nombre: "IVA importación (21%)", porcentaje: 21, clase: "Importacion" },
  { codigo: "EXPORT", nombre: "Exportación exenta", porcentaje: 0, clase: "Exportacion" },
];

describe("Tipos de IVA e IGIC", () => {
  it("la columna de una línea distingue los tipos que el % confunde", () => {
    expect(LISTA.map(etiquetaCorta)).toEqual(["IGIC 7%", "21%", "0%", "CAJA21", "IMPORT21", "EXPORT"]);
    expect(LISTA.map(etiquetaImpuesto)).toEqual(["IGIC general (7%)", "IVA general (21%)", "Exento", "Criterio de caja (21%)", "IVA importación (21%)", "Exportación exenta"]);
  });

  it("llama al impuesto por su nombre", () => {
    expect(nombreImpuesto([])).toBe("IVA");
    expect(nombreImpuesto(["IVA21", "ISP"])).toBe("IVA");
    expect(nombreImpuesto(["IGIC7", "igic3"])).toBe("IGIC");
    expect(nombreImpuesto(["IGIC7", "IVA21"])).toBe("Impuestos");
  });

  it("no ofrece los de compra al vender ni los de venta al comprar, y conserva el que ya tenía", () => {
    expect(impuestosDeVenta(LISTA).map((i) => i.codigo)).not.toContain("IMPORT21");
    expect(impuestosDeCompra(LISTA).map((i) => i.codigo)).not.toContain("EXPORT");
    // De un tipo que la empresa ya no ofrece no se sabe el %: se enseña su código, no «0%».
    expect(etiquetaCorta(conElActual(LISTA, "IVA8")[LISTA.length])).toBe("IVA8");
    expect(conElActual(LISTA, "IVA21")).toHaveLength(LISTA.length);
  });

  it("se compra con el IVA de venta si también se da en una compra", () => {
    expect(impuestoDeCompra("IGIC7", LISTA)?.codigo).toBe("IGIC7");
    expect(impuestoDeCompra("CAJA21", LISTA)?.codigo).toBe("IVA21");
    expect(impuestoDeCompra("EXPORT", LISTA)).toBeNull();
  });

  it("una línea en blanco sigue al general de la empresa; una escrita no cambia", () => {
    const escrita = { ...lineaNueva("IVA21"), descripcion: "Portes" };
    const lineas = [lineaNueva("IVA21"), escrita];
    expect(conIvaGeneral(lineas, "IGIC7").map((l) => l.codigoIva)).toEqual(["IGIC7", "IVA21"]);
    expect(conIvaGeneral(lineas, "IVA21")).toBe(lineas);
  });
});
