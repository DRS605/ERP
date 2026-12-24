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

  it("las familias enseñan lo que reciben sus artículos y se abren, o se crea una subfamilia, en la ficha React", async () => {
    const nada = { codigoIva: null, prefijoArticulos: null, unidad: null, margenObjetivo: null };
    ui.responder("/familias", { cuerpo: [
      { id: "f1", nombre: "Fruta <fresca>", codigo: "FRU", nivel: 0, rutaCompleta: "Fruta", activo: true, padreId: null, articulos: 3, efectivos: { ...nada, codigoIva: "IGIC3", prefijoArticulos: "FR-", unidad: "kg", margenObjetivo: 27.5 } },
      { id: "f2", nombre: "Cítricos", codigo: "CIT", nivel: 1, rutaCompleta: "Fruta > Cítricos", activo: false, padreId: "f1", articulos: 0, efectivos: { ...nada, codigoIva: "IGIC3" } },
    ] });
    await ui.win.vFamilias();
    const filas = [...ui.doc.querySelectorAll("#famBody tr")].map((f) => [...f.querySelectorAll("td")].map((c) => (c.textContent ?? "").replace(/\s+/g, " ").trim()));
    expect(filas[0]).toEqual(["Fruta <fresca>", "FRU", "FR-", "IGIC3", "kg", "27,5 %", "3", "+ Subfamilia Abrir"]);
    expect(filas[1]).toEqual(["└ Cítricos De baja", "CIT", "—", "IGIC3", "—", "—", "—", "Abrir"]);
    const marco = () => { const m = ui.doc.querySelector("iframe.ficha-react") as HTMLIFrameElement; return [m.getAttribute("src"), m.title]; };
    (ui.doc.querySelector("#famBody tr") as HTMLElement).click();
    expect(marco()).toEqual(["/app/ficha/familia/f1", "Ficha de la familia"]);
    ui.win.cerrarFichaReact();
    (ui.doc.querySelector("#famBody button") as HTMLElement).click();
    expect(marco()).toEqual(["/app/ficha/familia/nuevo?padre=f1", "Ficha de la familia"]);
    expect(ui.errores).toEqual([]);
  });

  it("el resumen trimestral enseña el IGIC aparte del 303", () => {
    const base = { modelo303: { resultado: 0, ivaDevengadoCuota: 0, ivaDeducibleCuota: 0 }, modelo130: { resultado: 0 } };
    const html = ui.win.panelResumen({ ...base, igic: { devengadoCuota: 70, deducibleCuota: 6, resultado: 64 } }, 2026) as string;
    expect(html).toContain("Modelo 420 · IGIC");
    expect(html).toContain("A ingresar");
    expect(ui.win.panelResumen({ ...base, igic: null }, 2026)).not.toContain("IGIC");
  });

  it("los cargos y abonos que se aplican siempre se listan con lo que son, a dónde van y a quién, y se abren en su ficha", async () => {
    const cargo = { esAbono: false, calculo: "Importe", destino: "Aparte", codigoIva: "IGIC7", ambito: "Global", activo: true };
    ui.responder("/parametros/cargos-defecto", { cuerpo: [
      { ...cargo, id: "k1", concepto: "Gestión", valor: 5, ambito: "Cliente", clienteDestinoId: "c1" },
      { ...cargo, id: "k2", concepto: "Ecotasa", valor: 0.05, calculo: "PorKilo", destino: "EnElPrecio" },
      { ...cargo, id: "k3", concepto: "Rappel", valor: 2.5, calculo: "Porcentaje", esAbono: true, ambito: "TipoCliente", tipoClienteDestino: "Mayorista", activo: false },
    ] });
    ui.doc.body.insertAdjacentHTML("beforeend", `<div id="prueba">${await ui.win.panelCargosDefectoHtml()}</div>`);
    const filas = [...ui.doc.querySelectorAll("#prueba tbody tr")].map((f) => f.textContent!.replace(/\s+/g, " "));
    expect(filas[0]).toContain("GestiónIncremento5,00 €Línea aparteIGIC7Frutas Teide SL");
    expect(filas[1]).toContain("EcotasaIncremento0,05 € por kiloIncluido en el precioTodos los clientes");
    expect(filas[2]).toContain("Rappel DesactivadoDescuento−2,5 %Línea aparteIGIC7Clientes de tipo Mayorista");
    const abiertas: unknown[][] = [];
    ui.win.abrirFichaReact = (...que: unknown[]) => abiertas.push(que);
    ui.doc.querySelector<HTMLElement>("#prueba tbody tr")!.click();
    ui.doc.querySelector<HTMLElement>("#prueba .btn:not(.ghost)")!.click();
    expect(abiertas).toEqual([["cargo-defecto", "k1"], ["cargo-defecto", null]]);
    expect(ui.errores).toEqual([]);
  });
});
