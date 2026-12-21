// T5a en la interfaz clásica: el gasto y la factura de un pedido proponen el IVA del régimen del proveedor
// (o su IVA por defecto) y su retención; el pedido de compra enseña las condiciones que toma de su ficha y
// pide confirmación si no llega a su pedido mínimo.
import { afterEach, beforeEach, describe, expect, it } from "vitest";
import { cargarInterfazClasica, type InterfazClasica } from "../test/interfazClasica";

const TIPOS_IVA = [
  { codigo: "IVA21", nombre: "IVA general", porcentaje: 21, clase: "Ordinario", activo: true },
  { codigo: "IVA10", nombre: "IVA reducido", porcentaje: 10, clase: "Ordinario", activo: true },
  { codigo: "INTRA", nombre: "Adquisición intracomunitaria", porcentaje: 0, clase: "Intracomunitario", activo: true },
  { codigo: "REAGP105", nombre: "REAGP ganadería", porcentaje: 10.5, clase: "AgriculturaCompensacion", activo: true },
  { codigo: "REAGP12", nombre: "REAGP agrícola", porcentaje: 12, clase: "AgriculturaCompensacion", activo: true },
  { codigo: "EXPORT", nombre: "Exportación", porcentaje: 0, clase: "Exportacion", activo: true },
];
const PROVEEDORES = [
  { id: "p1", nombre: "Transportes Reducido SL", nifFiscal: "B12345674", porcentajeIrpfDefecto: 0, regimenIva: "General", codigoIvaDefecto: "IVA10" },
  { id: "p2", nombre: "Maschinen GmbH", nifIva: "DE123456789", porcentajeIrpfDefecto: 0, regimenIva: "Intracomunitario", incoterm: "FCA", portes: "Debidos", plazoEntregaDias: 21 },
  { id: "p3", nombre: "Joaquín Pérez", nifFiscal: "11111111H", porcentajeIrpfDefecto: 2, claveRetencion: "H01", regimenIva: "Agricultura" },
  { id: "p4", nombre: "Papelería Turia SL", nifFiscal: "A11111119", porcentajeIrpfDefecto: 0, regimenIva: "General", codigoIvaDefecto: "IVA21", pedidoMinimo: 60, portes: "Pagados" },
];

describe("Interfaz clásica: IVA y condiciones de compra del proveedor", () => {
  let ui: InterfazClasica;
  const campo = (id: string) => ui.doc.getElementById(id) as HTMLInputElement | HTMLSelectElement;
  const poner = (id: string, valor: string) => {
    const el = campo(id);
    el.value = valor;
    el.dispatchEvent(new ui.win.Event("change", { bubbles: true }));
  };
  const guardar = async () => {
    (ui.doc.getElementById("modalOk") as HTMLButtonElement).click();
    await ui.esperar();
  };
  const cuerpoDe = (metodo: string, url: string) => ui.peticiones.find((p) => p.metodo === metodo && p.url === url)?.cuerpo as Record<string, unknown>;

  beforeEach(() => {
    ui = cargarInterfazClasica();
    ui.iniciarSesion();
    ui.responder("/tipos-iva", { cuerpo: TIPOS_IVA });
    ui.responder("/proveedores", { cuerpo: PROVEEDORES });
    ui.responder("/impuestos/claves-retencion", { cuerpo: [{ codigo: "G01", nombre: "Profesional", modelo: 111 }, { codigo: "H01", nombre: "Agrícola", modelo: 111 }] });
  });
  afterEach(() => ui.cerrar());

  it("el gasto propone el IVA de la ficha o de su régimen y su retención, y lo envía", async () => {
    ui.responder("/gastos", (p) => (p.metodo === "POST" ? { estado: 201, cuerpo: { id: "g1" } } : { cuerpo: [] }));
    await ui.win.modalGasto();
    await ui.esperar();
    const opciones = [...(campo("g_iva") as HTMLSelectElement).options].map((o) => o.value);
    expect(opciones).toContain("INTRA");
    expect(opciones).not.toContain("EXPORT");

    poner("g_prov", "p1");
    expect(campo("g_iva").value).toBe("IVA10");
    poner("g_prov", "p3");
    expect(campo("g_iva").value).toBe("REAGP12");
    expect(campo("g_irpf").value).toBe("2");
    expect(campo("g_clave").value).toBe("H01");
    poner("g_prov", "p2");
    expect(campo("g_iva").value).toBe("INTRA");
    expect(campo("g_irpf").value).toBe("0");

    poner("g_conc", "Recambios");
    poner("g_base", "850");
    await guardar();
    expect(cuerpoDe("POST", "/gastos")).toMatchObject({ proveedorId: "p2", codigoIva: "INTRA", porcentajeIrpf: 0 });
  });

  it("al facturar un pedido enseña el IVA repartido por tipos y la retención del proveedor", async () => {
    ui.responder("/compras/pedidos/pc1", { cuerpo: { id: "pc1", proveedorId: "p3", lineas: [] } });
    ui.responder("/proveedores/p3", { cuerpo: PROVEEDORES[2] });
    ui.responder("/compras/pedidos/pc1/facturar", { cuerpo: {} });
    const REPARTO = { porcentajeIrpf: 2, base: 300, cuota: 33, impuestos: [
      { codigoIva: "IVA21", nombre: "IVA general (21%)", porcentaje: 21, base: 100, cuota: 21 },
      { codigoIva: "IVA10", nombre: "IVA reducido", porcentaje: 10, base: 200, cuota: 12 },
    ] };
    const CON_UNO = { porcentajeIrpf: 2, base: 300, cuota: 36, impuestos: [{ codigoIva: "REAGP12", nombre: "REAGP agrícola", porcentaje: 12, base: 300, cuota: 36 }] };
    ui.responder("/compras/pedidos/pc1/propuesta-factura", (p) => ({ cuerpo: p.url.includes("codigoIva=REAGP12") ? CON_UNO : REPARTO }));
    await ui.win.modalFacturarPedido("pc1", true);
    await ui.esperar();
    // Sin fijar un tipo, lo reparte el servidor: régimen del proveedor o IVA de compra de cada artículo.
    expect(campo("fac_iva").value).toBe("");
    expect(campo("fac_irpf").value).toBe("2");
    const propuesta = () => ui.doc.getElementById("fac_prop")!.textContent!.replace(/\s+/g, " ");
    expect(propuesta()).toContain("IVA reducido (10%)");
    expect(propuesta()).toContain("Se registrarán 2 gastos");
    expect(propuesta()).toContain("Total de la factura327,00");
    poner("fac_iva", "REAGP12");
    await ui.esperar();
    expect(propuesta()).toContain("REAGP agrícola (12%)");
    expect(propuesta()).not.toContain("Se registrarán");
    poner("fac_num", "JP-12");
    await guardar();
    expect(cuerpoDe("POST", "/compras/pedidos/pc1/facturar")).toMatchObject({ codigoIva: "REAGP12", porcentajeIrpf: 2, numeroFacturaProveedor: "JP-12" });
  });

  it("el pedido enseña las condiciones de la ficha y pide confirmación bajo el pedido mínimo", async () => {
    ui.responder("/productos", { cuerpo: [] });
    ui.responder("/compras/pedidos", (p) => (p.metodo === "POST" ? { estado: 201, cuerpo: { id: "pc9" } } : { cuerpo: [] }));
    ui.responder(/\/compras\/sugerencias\/proveedor\//, { cuerpo: [] });
    await ui.win.modalPedido();
    await ui.esperar();
    poner("ped_provid", "p2");
    await ui.esperar();
    expect(campo("ped_cond").textContent).toBe("De su ficha: portes debidos · FCA · entrega en 21 días.");

    poner("ped_provid", "p4");
    await ui.esperar();
    expect(campo("ped_cond").textContent).toContain("pedido mínimo 60,00 €");
    const linea = ui.doc.querySelector("#ped_lineas .cmp-lped") as HTMLElement;
    (linea.querySelector(".lp-desc") as HTMLInputElement).value = "Folios";
    (linea.querySelector(".lp-cant") as HTMLInputElement).value = "2";
    (linea.querySelector(".lp-prec") as HTMLInputElement).value = "18";
    await guardar();

    expect(ui.confirmaciones[ui.confirmaciones.length - 1]).toBe("Papelería Turia SL pide un mínimo de 60,00 € por pedido y este suma 36,00 €. ¿Crear el pedido igualmente?");
    expect(cuerpoDe("POST", "/compras/pedidos")).toMatchObject({ proveedorId: "p4" });
  });
});
