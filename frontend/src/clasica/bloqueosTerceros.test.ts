// T6b en la interfaz clásica: las listas de clientes y proveedores marcan a quien tiene un bloqueo o aviso vigente de
// su lado (ventas para clientes, compras para proveedores), y los avisos que devuelve la API al operar se muestran
// hasta que se cierran. Los bloqueos se ponen y levantan en la ficha (la React).
import { afterEach, beforeEach, describe, expect, it } from "vitest";
import { cargarInterfazClasica, type InterfazClasica } from "../test/interfazClasica";

const pagina = (elementos: unknown[]) => ({ elementos, total: elementos.length, pagina: 1, totalPaginas: 1 });
const CLIENTE = { id: "c1", codigo: "C001", nombre: "Frutas Levante SL", nifFiscal: "B12345674", email: null, porcentajeIrpfDefecto: 0, activo: true, sujetoId: "s1" };
const CLIENTE_AVISO = { ...CLIENTE, id: "c2", codigo: "C002", nombre: "Bar Plaza", sujetoId: "s2" };
const CLIENTE_LIBRE = { ...CLIENTE, id: "c3", codigo: "C003", nombre: "Hornos Turia SL", sujetoId: "s3" };
const PROVEEDOR = { id: "p1", codigo: "P001", nombre: "Frutas Levante SL", nifFiscal: "B12345674", esAcreedor: false, formaPago: "Transferencia", porcentajeIrpfDefecto: 0, activo: true, sujetoId: "s1" };
const PROVEEDOR_BLOQ = { ...PROVEEDOR, id: "p2", codigo: "P002", nombre: "Envases Sur SL", sujetoId: "s4" };

const bloqueo = (b: Record<string, unknown>) => ({
  id: "b1", sujetoId: "s1", proceso: "Ventas", motivo: "Impagos", activo: true, nivel: "Bloqueo", vigente: true, ambito: "Venta", ...b,
});
const VIGENTES = [
  bloqueo({}),
  bloqueo({ id: "b2", sujetoId: "s2", proceso: "FacturasVenta", nivel: "Aviso", motivo: "Factura con <pedido>" }),
  bloqueo({ id: "b3", sujetoId: "s4", proceso: "Pagos", ambito: "Compra", motivo: "Embargo" }),
];

describe("Interfaz clásica: bloqueos y avisos de tercero", () => {
  let ui: InterfazClasica;
  const lista = () => ui.doc.getElementById("lsRes")!;
  const fila = (texto: string) => [...lista().querySelectorAll("tbody tr")].find((tr) => tr.textContent!.includes(texto)) as HTMLElement;

  beforeEach(() => {
    ui = cargarInterfazClasica();
    ui.iniciarSesion();
    ui.responder("/clientes/buscar", { cuerpo: pagina([CLIENTE, CLIENTE_AVISO, CLIENTE_LIBRE]) });
    ui.responder("/clientes", { cuerpo: [CLIENTE, CLIENTE_AVISO, CLIENTE_LIBRE] });
    ui.responder("/proveedores/buscar", { cuerpo: pagina([PROVEEDOR, PROVEEDOR_BLOQ]) });
    ui.responder("/contabilidad/subcuentas", { cuerpo: [] });
    ui.responder("/sujetos/bloqueos/vigentes", { cuerpo: VIGENTES });
  });

  afterEach(() => {
    expect(ui.errores).toEqual([]);
    ui.cerrar();
  });

  it("clientes: «Bloqueado» o «Con aviso» junto al nombre, con el motivo al pasar el ratón", async () => {
    ui.win.ir("clientes");
    await ui.esperar();
    const bloqueado = fila("Frutas Levante SL").querySelector(".pill.neg")!;
    expect(bloqueado.textContent).toBe("Bloqueado");
    expect(bloqueado.getAttribute("title")).toBe("Ventas: Impagos");
    const aviso = fila("Bar Plaza").querySelector(".pill.wait")!;
    expect(aviso.textContent).toBe("Con aviso");
    expect(aviso.getAttribute("title")).toBe("Facturas de venta: Factura con <pedido>");
    expect(fila("Hornos Turia SL").querySelector(".pill")).toBeNull();
  });

  it("proveedores: solo cuenta lo de compras (el bloqueo de ventas del mismo sujeto no lo marca)", async () => {
    ui.win.ir("proveedores");
    await ui.esperar();
    expect(fila("Envases Sur SL").querySelector(".pill.neg")?.textContent).toBe("Bloqueado");
    expect(fila("Envases Sur SL").querySelector(".pill.neg")?.getAttribute("title")).toBe("Pagos: Embargo");
    expect(fila("Frutas Levante SL").querySelector(".pill.neg")).toBeNull();
  });

  it("cada recarga de la lista vuelve a leer los bloqueos (al cerrar la ficha o cambiar un filtro)", async () => {
    ui.responder("/sujetos/bloqueos/vigentes", { cuerpo: [] });
    ui.win.ir("clientes");
    await ui.esperar();
    expect(fila("Frutas Levante SL").querySelector(".pill.neg")).toBeNull();

    ui.responder("/sujetos/bloqueos/vigentes", { cuerpo: VIGENTES });
    const estado = ui.doc.getElementById("lf_cl_est") as HTMLSelectElement;
    estado.value = "true";
    estado.dispatchEvent(new ui.win.Event("change"));
    await ui.esperar();
    expect(fila("Frutas Levante SL").querySelector(".pill.neg")?.textContent).toBe("Bloqueado");
  });

  it("si no se pueden leer los bloqueos, la lista sale igual sin marcas", async () => {
    ui.responder("/sujetos/bloqueos/vigentes", { estado: 403, cuerpo: { title: "Sin permiso" } });
    ui.win.ir("clientes");
    await ui.esperar();
    expect(fila("Frutas Levante SL")).toBeDefined();
    expect(lista().querySelector(".pill.neg, .pill.wait")).toBeNull();
  });

  it("los avisos de la API se quedan hasta cerrarlos y no se repiten", async () => {
    const texto = "El cliente Bar Plaza tiene un aviso en facturas de venta: Factura con <pedido>.";
    ui.responder("/facturas", { cuerpo: { id: "f1" }, cabeceras: { "X-Avisos": encodeURIComponent(JSON.stringify([texto])) } });
    await ui.win.api("/facturas", { method: "POST", body: "{}" });
    await ui.win.api("/facturas", { method: "POST", body: "{}" });
    const avisos = ui.doc.querySelectorAll("#avisosApi [role=alert]");
    expect(avisos).toHaveLength(1);
    expect(avisos[0].querySelector(".aviso-api-texto")?.textContent).toBe(texto);
    (avisos[0].querySelector("button[aria-label='Cerrar aviso']") as HTMLButtonElement).click();
    expect(ui.doc.querySelectorAll("#avisosApi [role=alert]")).toHaveLength(0);
  });
});
