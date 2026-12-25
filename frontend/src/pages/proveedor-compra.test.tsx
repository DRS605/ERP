import { describe, it, expect } from "vitest";
import { ivaDeCompra } from "../lib/regimenIva";

// T5a: las compras toman de la ficha del proveedor su IVA.

const TIPOS_IVA = [
  { codigo: "IVA21", nombre: "IVA general", porcentaje: 21, clase: "Ordinario", activo: true },
  { codigo: "IVA10", nombre: "IVA reducido", porcentaje: 10, clase: "Ordinario", activo: true },
  { codigo: "INTRA", nombre: "Adquisición intracomunitaria", porcentaje: 0, clase: "Intracomunitario", activo: true },
  { codigo: "REAGP105", nombre: "REAGP ganadería y pesca", porcentaje: 10.5, clase: "AgriculturaCompensacion", activo: true },
  { codigo: "REAGP12", nombre: "REAGP agrícola", porcentaje: 12, clase: "AgriculturaCompensacion", activo: true },
  { codigo: "EXPORT", nombre: "Exportación", porcentaje: 0, clase: "Exportacion", activo: true },
];

describe("IVA de compra según la ficha del proveedor", () => {
  it("sigue la misma regla que el servidor", () => {
    expect(ivaDeCompra({ regimenIva: "General", codigoIvaDefecto: null }, TIPOS_IVA)).toBeNull();
    expect(ivaDeCompra({ regimenIva: "General", codigoIvaDefecto: "iva10" }, TIPOS_IVA)).toBe("IVA10");
    expect(ivaDeCompra({ regimenIva: "Intracomunitario", codigoIvaDefecto: null }, TIPOS_IVA)).toBe("INTRA");
    expect(ivaDeCompra({ regimenIva: "Intracomunitario", codigoIvaDefecto: "IVA21" }, TIPOS_IVA)).toBe("INTRA");
    expect(ivaDeCompra({ regimenIva: "Agricultura", codigoIvaDefecto: null }, TIPOS_IVA)).toBe("REAGP12");
    expect(ivaDeCompra({ regimenIva: "Agricultura", codigoIvaDefecto: "REAGP105" }, TIPOS_IVA)).toBe("REAGP105");
  });
});
