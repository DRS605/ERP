// Interfaz clásica: en qué está cada presupuesto y qué se puede hacer con él. Lo que ya tiene el cliente no se cambia: se hace otra versión.
import { afterEach, beforeEach, describe, expect, it } from "vitest";
import { cargarInterfazClasica, type InterfazClasica } from "../test/interfazClasica";

let ui: InterfazClasica;
const p = (id: string, estado: string, situacion: string, total = 100) => ({ id, numeroCompleto: id.toUpperCase(), clienteId: "c1", clienteNombre: "Granja Sur", fecha: "2026-12-01", validez: "2026-12-31", estado, situacion, total });
const LISTA = [p("p1", "Borrador", "Borrador"), p("p2", "Enviado", "Enviado"), p("p3", "Enviado", "Caducado"), p("p4", "Aceptado", "EnPedido"), p("p5", "Rechazado", "Rechazado"), p("p6", "Sustituido", "Sustituido"), p("p7", "Aceptado", "EntregadoParcial")];
const fila = (id: string) => [...ui.doc.querySelectorAll("tbody tr")].find((tr) => tr.textContent!.includes(id.toUpperCase()))!;
const acciones = (id: string) => [...fila(id).querySelectorAll(".actbtn")].map((b) => b.getAttribute("title"));
const pedidas = (metodo: string, url: string) => ui.peticiones.filter((x) => x.metodo === metodo && x.url === url);
const abrir = async () => { await ui.win.vPresupuestos(); await ui.esperar(); };

beforeEach(() => {
  ui = cargarInterfazClasica();
  ui.iniciarSesion();
  ui.responder("/clientes", { cuerpo: [{ id: "c1", nombre: "Granja Sur", activo: true }] });
  for (const ruta of ["/productos", "/precios-venta"]) ui.responder(ruta, { cuerpo: [] });
  ui.responder("/presupuestos/p2/version", { estado: 201, cuerpo: { ...LISTA[0], id: "p8" } });
  ui.responder("/presupuestos/p8", { cuerpo: { ...LISTA[0], id: "p8", lineas: [{ productoId: null, descripcion: "Montaje", cantidad: 1, precioUnitario: 40, porcentajeDescuento: 0, codigoIva: "IVA21" }] } });
  ui.responder("/presupuestos/p2/enviar", { estado: 204, cuerpo: "", tipo: "" });
  ui.responder("/presupuestos/p2/destinatarios", { cuerpo: [] });
  ui.responder("/presupuestos/p2/rechazar", { cuerpo: LISTA[4] });
  ui.responder("/presupuestos", (x) => (x.metodo === "POST" ? { estado: 201, cuerpo: { id: "x1" } } : { cuerpo: LISTA }));
});
afterEach(() => {
  expect(ui.errores).toEqual([]);
  ui.cerrar();
});

describe("Interfaz clásica: los presupuestos", () => {
  it("dice en qué está cada uno, y solo se acepta o se rechaza lo que está sin contestar", async () => {
    await abrir();
    for (const [id, nombre] of [["p1", "Borrador"], ["p2", "Enviado"], ["p3", "Caducado"], ["p4", "En pedido"], ["p5", "Rechazado"], ["p6", "Sustituido"], ["p7", "Entregado en parte"]]) expect(fila(id).querySelector(".pill")!.textContent).toBe(nombre);
    expect(acciones("p1")).toEqual(["Convertir en factura", "Convertir en pedido de venta", "Editar", "Descargar PDF", "Enviar por email", "Rechazar"]);
    expect(acciones("p3")).toEqual(["Convertir en factura", "Convertir en pedido de venta", "Hacer otra versión", "Descargar PDF", "Enviar por email", "Rechazar"]);
    expect(acciones("p4")).toEqual(["Descargar PDF", "Enviar por email"]);
    expect(acciones("p6")).toEqual(["Descargar PDF"]);
    const cifras = [...ui.doc.querySelectorAll(".kpi .val")].map((v) => v.textContent!.replace(/\s/g, " "));
    expect(cifras).toEqual(["6", "300,00 €", "2", "33%"]);
  });

  it("lo que ya tiene el cliente se cambia con otra versión, que se abre para escribirla", async () => {
    await abrir();
    ui.win.confirm = () => true;
    await ui.win.versionPresupuesto("p2");
    await ui.esperar();
    expect(pedidas("POST", "/presupuestos/p2/version")).toHaveLength(1);
    expect((ui.doc.getElementById("f_validez") as HTMLSelectElement).value).toBe("30");
  });

  it("al enviarlo se vuelve a leer la lista, y al rechazarlo se dice por qué", async () => {
    await abrir();
    ui.win.prompt = () => "compras@sur.es";
    await ui.win.enviarPresupuesto("p2");
    await ui.esperar();
    expect(pedidas("GET", "/presupuestos")).toHaveLength(2);
    ui.win.prompt = () => " Caro ";
    await ui.win.rechazarPresupuesto("p2");
    expect(pedidas("POST", "/presupuestos/p2/rechazar")[0].cuerpo).toEqual({ motivo: "Caro" });
    ui.win.prompt = () => null;
    await ui.win.rechazarPresupuesto("p2");
    expect(pedidas("POST", "/presupuestos/p2/rechazar")).toHaveLength(1);
  });

  it("uno nuevo vale los días que tenga puestos la empresa", async () => {
    await ui.win.modalPresupuestoVenta();
    await ui.esperar();
    expect((ui.doc.getElementById("f_validez") as HTMLSelectElement).value).toBe("");
    (ui.win as unknown as { eval: (c: string) => void }).eval('comboSet("f_cli","c1"); _facLineas=[{descripcion:"Montaje",cantidad:1,precio:40,iva:"IVA21",dto:0}]');
    ui.doc.getElementById("modalOk")!.click();
    await ui.esperar();
    expect(pedidas("POST", "/presupuestos")[0].cuerpo).toMatchObject({ clienteId: "c1", diasValidez: null, lineas: [{ descripcion: "Montaje" }] });
  });
});
