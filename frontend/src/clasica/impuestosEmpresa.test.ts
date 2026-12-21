// A3a en la interfaz clásica: los editores ofrecen los tipos de IVA (y de IGIC) de la empresa, no una lista fija; la
// familia lleva IVA de compra y dice qué hereda; un artículo sin recargo no lo suma.
import { afterEach, beforeEach, describe, expect, it } from "vitest";
import { cargarInterfazClasica, type InterfazClasica } from "../test/interfazClasica";

const IMPUESTOS = [
  { codigo: "IGIC7", nombre: "IGIC general (7%)", porcentaje: 7, recargoEquivalencia: 0, clase: "Igic" },
  { codigo: "IGIC3", nombre: "IGIC reducido (3%)", porcentaje: 3, recargoEquivalencia: 0, clase: "Igic" },
  { codigo: "IVA21", nombre: "IVA general (21%)", porcentaje: 21, recargoEquivalencia: 5.2, clase: "Ordinario" },
  { codigo: "IMPORT21", nombre: "IVA importación (21%)", porcentaje: 21, recargoEquivalencia: 0, clase: "Importacion" },
  { codigo: "EXPORT", nombre: "Exportación exenta", porcentaje: 0, recargoEquivalencia: 0, clase: "Exportacion" },
];
const PRODUCTOS = [
  { id: "a1", nombre: "Plátano", referencia: "001", precioUnitario: 10, codigoIva: "IGIC3", seVende: true, tipo: "Bien" },
  { id: "a2", nombre: "Tractor", referencia: "002", precioUnitario: 100, codigoIva: "IVA21", seVende: true, tipo: "Bien", sinRecargo: true },
  { id: "a3", nombre: "Detergente", referencia: "003", precioUnitario: 100, codigoIva: "IVA21", seVende: true, tipo: "Bien" },
];

describe("Interfaz clásica: tipos de IVA de la empresa", () => {
  let ui: InterfazClasica;
  const campo = (id: string) => ui.doc.getElementById(id) as HTMLInputElement & HTMLSelectElement;
  const codigos = (sel: HTMLSelectElement) => [...sel.options].map((o) => o.value);
  const texto = (id: string) => ui.doc.getElementById(id)!.textContent!.replace(/\s+/g, " ");

  beforeEach(() => {
    ui = cargarInterfazClasica();
    ui.iniciarSesion();
    ui.responder("/impuestos", { cuerpo: IMPUESTOS });
    ui.responder("/clientes", { cuerpo: [{ id: "c1", nombre: "Frutas Teide SL", porcentajeIrpfDefecto: 0 }] });
    ui.responder("/productos", { cuerpo: PRODUCTOS });
  });
  afterEach(() => ui.cerrar());

  it("la factura ofrece los tipos de venta de la empresa, empieza por el general y llama al impuesto por su nombre", async () => {
    await ui.win.modalFactura();
    await ui.esperar();
    const iva = ui.doc.querySelector<HTMLSelectElement>("#f_lineas select[onchange*='.iva=']")!;
    expect(iva.value).toBe("IGIC7");
    expect(codigos(iva)).toEqual(["IGIC7", "IGIC3", "IVA21", "EXPORT"]);
    expect([...iva.options].map((o) => o.text)).toEqual(["IGIC 7%", "IGIC 3%", "21%", "EXPORT"]);

    await ui.win.facLineaProd(0, "a1");
    await ui.esperar();
    expect(texto("f_total")).toContain("IGIC 0,30");
    expect(texto("f_totales")).toContain("Base IGIC 3%");
    expect(ui.errores).toEqual([]);
  });

  it("un artículo sin recargo en su ficha no lo suma y otro sí", async () => {
    await ui.win.modalFactura();
    await ui.esperar();
    campo("f_recargo").checked = true;
    await ui.win.facLineaProd(0, "a2");
    await ui.esperar();
    expect(texto("f_total")).not.toContain("Recargo");
    await ui.win.facLineaProd(1, "a3");
    await ui.esperar();
    expect(texto("f_total")).toContain("Recargo 5,20");
  });

  it("la familia elige IVA de venta y de compra del catálogo y dice qué hereda", async () => {
    ui.responder("/familias", (p) => (p.metodo === "POST" ? { estado: 201, cuerpo: { id: "f9" } } : {
      cuerpo: [{ id: "f1", nombre: "Fruta", codigo: "FRU", nivel: 0, rutaCompleta: "Fruta", activo: true, padreId: null, codigoIvaDefecto: "IGIC3", codigoIvaEfectivo: "IGIC3", codigoIvaCompraEfectivo: null }],
    }));
    await ui.win.vFamilias();
    await ui.win.modalFamilia();
    await ui.esperar();
    expect(campo("fa_iva").options[0].text).toBe("El general de la empresa (IGIC7)");
    expect(codigos(campo("fa_ivac"))).toEqual(["", "IGIC7", "IGIC3", "IVA21", "IMPORT21"]);
    campo("fa_padre").value = "f1";
    campo("fa_padre").dispatchEvent(new ui.win.Event("change", { bubbles: true }));
    expect(campo("fa_iva").options[0].text).toBe("El de Fruta (IGIC3)");
    expect(campo("fa_ivac").options[0].text).toBe("El mismo que el de venta");
    campo("fa_nombre").value = "Plátano";
    campo("fa_ivac").value = "IGIC7";
    (ui.doc.getElementById("modalOk") as HTMLButtonElement).click();
    await ui.esperar();
    expect(ui.peticiones.find((p) => p.metodo === "POST" && p.url === "/familias")?.cuerpo).toMatchObject({ nombre: "Plátano", padreId: "f1", codigoIvaDefecto: null, codigoIvaCompraDefecto: "IGIC7" });
  });

  it("la familia cambia sus cuentas en la empresa y conserva las que van por tipo de cliente", async () => {
    ui.responder("/familias", { cuerpo: [{ id: "f2", nombre: "Miel", codigo: "MIE", nivel: 0, rutaCompleta: "Miel", activo: true, padreId: null }] });
    ui.responder("/familias/f2", { cuerpo: { id: "f2" } });
    ui.responder("/contabilidad/cuentas-articulo", { cuerpo: [{ codigo: "700", nombre: "Ventas de mercaderías", enPlan: true }, { codigo: "600", nombre: "Compras de mercaderías", enPlan: true }] });
    const exportacion = { uso: "Ventas", tipoTercero: "Exportación", cuenta: "70020" };
    ui.responder("/familias/f2/cuentas", (p) => ({ cuerpo: { cuentas: p.metodo === "PUT" ? [] : [{ uso: "Ventas", tipoTercero: null, cuenta: "70010" }, exportacion], heredadas: [{ uso: "Compras", tipoTercero: null, cuenta: "60010", origen: "Alimentación" }] } }));
    await ui.win.vFamilias();
    await ui.win.modalFamilia("f2");
    await ui.esperar();
    const cuentas = ui.doc.getElementById("fa_cuentas") as HTMLElement;
    const cuenta = (uso: string) => ui.doc.getElementById(`fa_cta_${uso}`) as HTMLInputElement;
    expect(cuenta("Ventas").value).toBe("70010");
    expect(cuentas.textContent).toContain("Vacía: la 60010 de Alimentación");
    expect(cuentas.textContent).toContain("Por tipo de tercero: ventas a Exportación: 70020.");
    expect([...ui.doc.querySelectorAll("#fa_ctas_632 option")].map((o) => (o as HTMLOptionElement).value)).toEqual(["600"]);
    cuenta("DevolucionVentas").value = "708";
    (ui.doc.getElementById("modalOk") as HTMLButtonElement).click();
    await ui.esperar();
    expect(ui.peticiones.find((p) => p.metodo === "PUT" && p.url === "/familias/f2/cuentas")?.cuerpo).toEqual({
      cuentas: [{ uso: "Ventas", tipoTercero: null, cuenta: "70010" }, { uso: "DevolucionVentas", tipoTercero: null, cuenta: "708" }, exportacion],
    });
  });

  it("el resumen trimestral enseña el IGIC aparte del 303", () => {
    const base = { modelo303: { resultado: 0, ivaDevengadoCuota: 0, ivaDeducibleCuota: 0 }, modelo130: { resultado: 0 } };
    const html = ui.win.panelResumen({ ...base, igic: { devengadoCuota: 70, deducibleCuota: 6, resultado: 64 } }, 2026) as string;
    expect(html).toContain("Modelo 420 · IGIC");
    expect(html).toContain("A ingresar");
    expect(ui.win.panelResumen({ ...base, igic: null }, 2026)).not.toContain("IGIC");
  });

  it("los cargos por defecto ofrecen los tipos de cliente, los clientes y los tipos de IVA, cada uno en su sitio", async () => {
    ui.responder("/parametros/cargos-defecto", { cuerpo: [{ id: "k1", concepto: "Gestión", porcentaje: false, valor: 5, codigoIva: "IGIC7", ambito: "Cliente", clienteDestinoId: "c1", activo: true }] });
    ui.responder("/tipos-tercero", { cuerpo: [{ id: "t1", nombre: "Mayorista" }] });
    ui.doc.body.insertAdjacentHTML("beforeend", `<div id="prueba">${await ui.win.panelCargosDefectoHtml()}</div>`);
    expect(texto("prueba")).toContain("Cliente: Frutas Teide SL");
    expect(codigos(campo("cd_tipocli"))).toEqual(["Mayorista"]);
    expect([...campo("cd_cli").options].map((o) => o.text)).toEqual(["Frutas Teide SL"]);
    expect(campo("cd_iva").value).toBe("IGIC7");
    expect(ui.errores).toEqual([]);
  });
});
