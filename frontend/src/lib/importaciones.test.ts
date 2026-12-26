import { describe, expect, it } from "vitest";
import {
  basesCalculadas, conFacturas, cuerpoDua, deAnterior, duaPorCalcular, duaVacio, faltaEnDua, filtrosDeDuas, formularioDeDua, gravamenVacio, situacionDeDua, tipoVacio, type FormularioDua,
} from "./importaciones";
import { declaracionDua, facturaImportada, inicioDua, MRN } from "./importaciones.fixture";

const conDerechos = (f: FormularioDua, importe: string): FormularioDua => ({ ...f, gravamenes: [{ ...gravamenVacio(), importe }] });

describe("Declaraciones de importación", () => {
  it("los aranceles se reparten entre los tipos según lo que vale su mercancía, sin perder un céntimo", () => {
    const f = { ...conDerechos(duaVacio(), "100"), valorEnAduana: "1000", impuestos: [tipoVacio("IVA21", 700), tipoVacio("IVA10", 200), tipoVacio("IVA4", 100)] };
    expect(basesCalculadas(f)).toEqual([770, 220, 110]);
    expect(basesCalculadas({ ...f, valorEnAduana: "1000.01" }).reduce((a, b) => a + b, 0)).toBeCloseTo(1100.01, 2);
    // Sin saber lo que vale cada una, todo va al primero menos en el último, que lleva lo que falta.
    expect(basesCalculadas({ ...f, impuestos: [tipoVacio("IVA21")] })).toEqual([1100]);
  });

  it("al cambiar las facturas se recalcula lo que salía de ellas y se queda lo escrito", () => {
    const una = inicioDua();
    const dos = inicioDua({ facturas: [facturaImportada(), facturaImportada({ facturaId: "f2", total: 500 })], valorEnAduana: 1500, impuestos: [{ codigoIva: "IVA21", base: 1000 }, { codigoIva: "IVA10", base: 500 }], albaranes: [] });
    const f = conFacturas(duaVacio(), null, una, "IVA21");
    expect([f.valorEnAduana, f.impuestos.map((i) => i.codigoIva), f.imputa?.albaranes.map((a) => a.id)]).toEqual(["1000", ["IVA21"], ["ac1"]]);
    const otra = conFacturas(f, una, dos, "IVA21");
    expect([otra.valorEnAduana, otra.impuestos.map((i) => [i.codigoIva, i.mercancia]), otra.imputa]).toEqual(["1500", [["IVA21", 1000], ["IVA10", 500]], null]);
    // Con el flete en el valor en aduana y la cuota de la declaración puestos a mano.
    const escrita = { ...f, valorEnAduana: "1040", impuestos: [{ ...f.impuestos[0], cuota: "218.41" }] };
    const despues = conFacturas(escrita, una, dos, "IVA21");
    expect([despues.valorEnAduana, despues.impuestos[0].cuota]).toEqual(["1040", "218.41"]);
    // Sin facturas queda el tipo general para escribir la base.
    expect(conFacturas(f, una, inicioDua({ facturas: [], albaranes: [], valorEnAduana: 0, impuestos: [] }), "IVA21").impuestos).toEqual([tipoVacio("IVA21")]);
  });

  it("lo que se envía: el representante o la forma de pago, los aranceles imputados y las bases", () => {
    const f = { ...conDerechos(conFacturas(duaVacio(), null, inicioDua(), "IVA21"), "50"), numero: MRN, representante: { id: "ag1", nombre: "Aduanas Levante" }, formaPagoId: "fp1" };
    const c = cuerpoDua(f);
    expect([c.proveedorId, c.formaPagoId, c.dua.pago]).toEqual(["ag1", null, "Representante"]);
    expect(c.lineas).toEqual([expect.objectContaining({ precioUnitario: 50, referenciaProveedor: "A00", cuenta: "600", imputa: { reparto: "PorImporte", albaranes: ["ac1"] } })]);
    expect(c.dua.impuestos).toEqual([{ codigoIva: "IVA21", base: 1050, cuota: null, recargo: null, porcentajeDeducible: null }]);
    const directo = cuerpoDua({ ...f, pago: "Aduana" });
    expect([directo.proveedorId, directo.formaPagoId]).toEqual([null, "fp1"]);
  });

  it("se calcula aunque falten el número o el representante, y no sin importes", () => {
    const f = conDerechos(conFacturas(duaVacio(), null, inicioDua(), "IVA21"), "50");
    expect(faltaEnDua(f)).toContain("MRN");
    const previa = duaPorCalcular(f)!.factura;
    expect([previa.numeroFacturaProveedor, previa.dua.pago]).toEqual(["00ES00000000000000", "Aduana"]);
    expect(duaPorCalcular({ ...f, numero: "26 es 0046-1110000012", representante: { id: "ag1", nombre: "A" } })!.factura).toMatchObject({ numeroFacturaProveedor: MRN, proveedorId: "ag1", dua: { pago: "Representante" } });
    expect(duaPorCalcular({ ...duaVacio(), impuestos: [tipoVacio("IVA21")] })).toBeNull();
    // Una rectificación que solo baja la base también se calcula.
    expect(duaPorCalcular({ ...duaVacio("Rectificacion"), impuestos: [{ ...tipoVacio("IVA21"), base: "-100" }] })!.factura.dua.anteriorNumero).toBe("00ES00000000000000");
  });

  it("al corregirla, las bases que salían de los aranceles siguen saliendo de ellos", () => {
    const f = formularioDeDua(declaracionDua());
    expect([f.impuestos[0].base, f.impuestos[0].cuota, f.gravamenes[0].importe, basesCalculadas(f)[0]]).toEqual(["", "", "50", 1050]);
    expect(basesCalculadas({ ...f, gravamenes: [{ ...f.gravamenes[0], importe: "80" }] })).toEqual([1080]);
    // Con otra base y otra cuota, se respetan.
    const ajustada = declaracionDua();
    ajustada.desglose = [{ ...ajustada.desglose[0], base: 1100, cuota: 231.02 }];
    expect(formularioDeDua(ajustada).impuestos[0]).toMatchObject({ base: "1100", cuota: "231.02" });
  });

  it("la que rectifica toma su número, su aduana y sus tipos, sin importes", () => {
    const f = deAnterior(duaVacio("Rectificacion"), declaracionDua(), "IVA21");
    expect([f.numero, f.anteriorId, f.anteriorFecha, f.aduana, f.representante?.id, f.valorEnAduana]).toEqual([MRN, "d1", "2026-12-14", "ES004611 Valencia marítima", "ag1", ""]);
    expect(f.impuestos.map((i) => [i.codigoIva, i.base])).toEqual([["IVA21", ""]]);
    const complementaria = deAnterior(duaVacio("Complementaria"), declaracionDua(), "IVA21");
    expect([complementaria.numero, faltaEnDua(complementaria)]).toEqual(["", "Indica el número de la liquidación."]);
    expect(faltaEnDua({ ...duaVacio("Complementaria"), numero: "LC123", pago: "Aduana" })).toBe("Indica la declaración a la que corresponde.");
  });

  it("su situación depende de quién la paga", () => {
    const f = declaracionDua();
    const directa = declaracionDua({}, { pago: "Aduana" });
    expect(situacionDeDua(f, [], null)).toBe("PorLiquidar");
    expect(situacionDeDua(f, [{ id: "x", numero: "FC2026/00003" }], null)).toBe("Liquidado");
    expect([null, 270.5, 0, -10].map((pendiente) => situacionDeDua(directa, [], pendiente))).toEqual([null, "PorPagar", "Pagado", "AFavor"]);
    expect(situacionDeDua(declaracionDua({}, { liquidado: 0 }), [], 0)).toBe("SinPago");
    expect(situacionDeDua(declaracionDua({ estado: "Anulado" }), [], 0)).toBe("Anulado");
  });

  it("los filtros de la dirección", () => {
    expect(filtrosDeDuas(new URLSearchParams("situacion=PorLiquidar&desde=2026-01-01"))).toMatchObject({ situacion: "PorLiquidar", desde: "2026-01-01", texto: "" });
    expect(filtrosDeDuas(new URLSearchParams("situacion=Otra")).situacion).toBe("");
  });
});
