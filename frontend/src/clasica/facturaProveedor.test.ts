// B0-6 en la interfaz clásica: el gasto lleva el nº y el NIF de la factura del proveedor y la clave de
// retención; la ficha del proveedor guarda su clave; facturar un pedido pide el nº y la fecha; Informes
// enseña el modelo 115.
import { afterEach, beforeEach, describe, expect, it } from "vitest";
import { cargarInterfazClasica, type InterfazClasica } from "../test/interfazClasica";

const CLAVES = [
  { codigo: "G01", clave: "G", subclave: "01", modelo: 111, nombre: "Actividad profesional: tipo general" },
  { codigo: "H02", clave: "H", subclave: "02", modelo: 111, nombre: "Actividad agrícola o ganadera (2 %)" },
  { codigo: "ARR", clave: "ARR", subclave: "", modelo: 115, nombre: "Arrendamiento de inmueble urbano (modelo 115)" },
];
const PROVEEDORES = [{ id: "pr1", nombre: "Inmuebles Centro SL", nifFiscal: "B12345674", nifIva: null, porcentajeIrpfDefecto: 19, claveRetencion: "ARR" }];

describe("Interfaz clásica: factura del proveedor y clave de retención", () => {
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
    ui.responder("/impuestos/claves-retencion", { cuerpo: CLAVES });
    ui.responder("/proveedores", { cuerpo: PROVEEDORES });
  });

  afterEach(() => {
    expect(ui.errores).toEqual([]);
    ui.cerrar();
  });

  it("«Nuevo gasto» toma de la ficha el NIF, el IRPF y la clave, y los envía con el nº de factura", async () => {
    ui.responder("/gastos", (p) => (p.metodo === "POST" ? { estado: 201, cuerpo: { id: "g1" } } : { cuerpo: [] }));
    await ui.win.modalGasto();
    expect(ui.tituloModal()).toBe("Nuevo gasto");
    expect([...(campo("g_clave") as HTMLSelectElement).options].map((o) => o.value)).toEqual(["G01", "H02", "ARR"]);

    poner("g_conc", "Alquiler marzo");
    poner("g_prov", "pr1");
    expect(campo("g_nif").value).toBe("B12345674");
    expect(campo("g_irpf").value).toBe("19");
    expect(campo("g_clave").value).toBe("ARR");
    poner("g_num", "ALQ-3");
    poner("g_base", "1000");
    await guardar();

    expect(cuerpoDe("POST", "/gastos")).toMatchObject({
      concepto: "Alquiler marzo", proveedorId: "pr1", numeroFacturaProveedor: "ALQ-3", proveedorNif: "B12345674", claveRetencion: "ARR", porcentajeIrpf: 19,
    });
  });

  it("«Editar gasto» envía el nº, el NIF y la clave", async () => {
    ui.responder("/gastos/g1", (p) =>
      p.metodo === "PUT"
        ? { cuerpo: {} }
        : {
            cuerpo: {
              id: "g1", concepto: "Alquiler marzo", fecha: "2026-03-01", proveedorId: null, proveedorTexto: "Casero",
              porcentajeIrpf: 19, claveRetencion: "ARR", numeroFacturaProveedor: "ALQ-3", proveedorNif: "12345678Z",
            },
          },
    );
    await ui.win.modalEditarGasto("g1");
    expect(campo("eg_num").value).toBe("ALQ-3");
    expect(campo("eg_clave").value).toBe("ARR");
    poner("eg_num", "ALQ-3B");
    poner("eg_clave", "G01");
    await guardar();

    expect(cuerpoDe("PUT", "/gastos/g1")).toMatchObject({ numeroFacturaProveedor: "ALQ-3B", proveedorNif: "12345678Z", claveRetencion: "G01" });
  });

  it("«Facturar pedido» envía el nº y la fecha de la factura del proveedor", async () => {
    ui.responder("/compras/pedidos/pc1/facturar", { cuerpo: {} });
    await ui.win.modalFacturarPedido("pc1");
    await ui.esperar();
    poner("fac_num", "E-7781");
    poner("fac_fecha", "2026-03-20");
    await guardar();

    expect(cuerpoDe("POST", "/compras/pedidos/pc1/facturar")).toEqual({ codigoIva: "IVA21", porcentajeIrpf: 0, numeroFacturaProveedor: "E-7781", fechaFactura: "2026-03-20" });
  });

  it("la ficha del proveedor guarda su clave de retención", async () => {
    ui.responder("/proveedores/pr1", { cuerpo: {} });
    await ui.win.modalProveedor({ ...PROVEEDORES[0], email: null, codigo: null, formaPago: "Transferencia", activo: true });
    expect(campo("pr_clave").value).toBe("ARR");
    poner("pr_clave", "H02");
    await guardar();

    expect(cuerpoDe("PUT", "/proveedores/pr1")).toMatchObject({ claveRetencion: "H02" });
  });

  it("Informes enseña el 115 y cuenta los perceptores como número, no como euros", () => {
    ui.ejecutar("trimSel=1");
    const html = ui.win.panelRetenciones(
      { numeroPerceptores: 2, basePercepciones: 1500, retenciones: 225, totalAIngresar: 225 },
      { perceptores: [{ clave: "H", subclave: "02", nombre: "Agrícola Pérez", nif: "11111111H", basePercepciones: 2000, retenciones: 40 }], perceptoresSinNif: [], totalPercepciones: 2000, totalRetenciones: 40 },
      2026,
      { numeroPerceptores: 1, baseRetenciones: 1000, retenciones: 190, totalAIngresar: 190, perceptores: [] },
    ) as string;
    const div = ui.doc.createElement("div");
    div.innerHTML = html;
    const texto = div.textContent!.replace(/\s+/g, " ");

    expect(texto).toContain("Modelo 115 · Alquileres");
    expect(texto).toContain("Clave H02");
    expect(texto).toMatch(/Nº de perceptores\s*2(?!,)/);
    expect(texto).not.toMatch(/Nº de perceptores\s*2,00/);
    expect([...div.querySelectorAll("button")].map((b) => b.textContent)).toContain("↓ CSV 115");
  });
});
