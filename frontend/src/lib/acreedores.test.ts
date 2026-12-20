import { describe, expect, it } from "vitest";
import { proponerAcreedor, retieneComoPersonaFisica, textoPropuesta } from "./acreedores";
import type { DescripcionTipoAcreedor } from "./tipos";

const PROFESIONAL: DescripcionTipoAcreedor = {
  tipo: "Profesional", nombre: "Profesional independiente", descripcion: "", cuentaGasto: "623",
  regimenIva: "General", codigoIvaDefecto: null, irpfPersonaFisica: 15, irpfEntidad: 0, claveRetencion: "G01",
};
const ARRENDADOR: DescripcionTipoAcreedor = { ...PROFESIONAL, tipo: "Arrendador", cuentaGasto: "621", irpfPersonaFisica: 19, irpfEntidad: 19, claveRetencion: "ARR" };
const ADMINISTRACION: DescripcionTipoAcreedor = { ...PROFESIONAL, tipo: "Administracion", cuentaGasto: "631", codigoIvaDefecto: "NOSUJETO", irpfPersonaFisica: 0, claveRetencion: null };

describe("Propuesta fiscal de un acreedor (como TiposAcreedor del servidor)", () => {
  it.each([
    ["12345678Z", true],
    ["x1234567l", true],
    ["E12345674", true],
    ["J12345674", true],
    ["B12345674", false],
    ["A58818501", false],
    ["12345678A", false],
    ["DE123456789", false],
    ["", false],
    [null, false],
  ])("%s se retiene como persona física: %s", (nif, esperado) => {
    expect(retieneComoPersonaFisica(nif)).toBe(esperado);
  });

  it("propone la retención de persona física o la de sociedad, y sin retención no hay clave", () => {
    expect(proponerAcreedor(PROFESIONAL, "12345678Z")).toEqual({ regimenIva: "General", codigoIvaDefecto: null, porcentajeIrpf: 15, claveRetencion: "G01" });
    expect(proponerAcreedor(PROFESIONAL, "B12345674")).toEqual({ regimenIva: "General", codigoIvaDefecto: null, porcentajeIrpf: 0, claveRetencion: null });
    expect(proponerAcreedor(ARRENDADOR, "B12345674").claveRetencion).toBe("ARR");
  });

  it("resume la propuesta en una línea", () => {
    expect(textoPropuesta(proponerAcreedor(ARRENDADOR, "B12345674"))).toBe("Retención del 19 % (ARR) · IVA general");
    expect(textoPropuesta(proponerAcreedor(ADMINISTRACION, null))).toBe("Sin retención · sin IVA (no sujeto)");
    expect(textoPropuesta({ regimenIva: "General", codigoIvaDefecto: "IVA10", porcentajeIrpf: 7, claveRetencion: "G01" })).toBe("Retención del 7 % (G01) · IVA del 10 %");
  });
});
