// T5c en la interfaz clásica: las fichas de cliente y de proveedor son las de la interfaz React. «Editar»
// y «+ Nuevo» abren /app/ficha/… en un marco a pantalla completa, le pasan la sesión por localStorage y
// atienden sus avisos (postMessage): al guardar se cierra, avisa y refresca la lista; al cerrar deja la
// sesión de la app React como estaba.
import { afterEach, beforeEach, describe, expect, it } from "vitest";
import { cargarInterfazClasica, type InterfazClasica } from "../test/interfazClasica";

const CLIENTES = [{ id: "c1", codigo: "C001", nombre: "Frutas Levante SL", nifFiscal: "B12345674", email: null, porcentajeIrpfDefecto: 0 }];
const PROVEEDORES = [{ id: "p1", codigo: "P001", nombre: "Envases Sur SL", nifFiscal: "B76543210", esAcreedor: false, formaPago: "Transferencia", porcentajeIrpfDefecto: 0 }];
const pagina = (elementos: unknown[]) => ({ elementos, total: elementos.length, pagina: 1, totalPaginas: 1 });

describe("Interfaz clásica: la ficha de cliente y proveedor es la React", () => {
  let ui: InterfazClasica;
  const marco = () => ui.doc.querySelector("iframe.ficha-react") as HTMLIFrameElement | null;
  const ruta = (fr: HTMLIFrameElement) => new URL(fr.src).pathname + new URL(fr.src).search;
  const avisar = (datos: unknown, opc: { origen?: string; fuente?: Window | null } = {}) => {
    const fr = marco();
    ui.win.dispatchEvent(
      new ui.win.MessageEvent("message", {
        data: datos,
        origin: opc.origen ?? ui.win.location.origin,
        source: (opc.fuente === undefined ? fr?.contentWindow : opc.fuente) as MessageEventSource | null,
      }),
    );
  };
  const pedidas = (url: string) => ui.peticiones.filter((p) => p.metodo === "GET" && p.url.split("?")[0] === url).length;

  beforeEach(() => {
    ui = cargarInterfazClasica();
    ui.iniciarSesion();
    ui.responder("/clientes/buscar", { cuerpo: pagina(CLIENTES) });
    ui.responder("/clientes", { cuerpo: CLIENTES });
    ui.responder("/proveedores/buscar", { cuerpo: pagina(PROVEEDORES) });
    ui.responder("/contabilidad/subcuentas", (p) => ({ cuerpo: p.url.includes("tipo=Cliente") ? [{ terceroId: "c1", cuentaCodigo: "43000001" }] : [] }));
    ui.win.localStorage.removeItem("alxor.sesion");
  });

  afterEach(() => {
    expect(ui.errores).toEqual([]);
    ui.cerrar();
  });

  it("«Editar» abre la ficha React del cliente con la sesión, y al guardar cierra, avisa y refresca la lista", async () => {
    ui.win.localStorage.setItem("alxor.sesion", '{"token":"de-la-app-react"}');
    ui.win.ir("clientes");
    await ui.esperar();
    expect(ui.doc.getElementById("lsRes")?.textContent).toContain("43000001");

    (ui.doc.querySelector("button[title='Editar']") as HTMLButtonElement).click();
    await ui.esperar();
    const fr = marco();
    expect(fr).not.toBeNull();
    expect(ruta(fr!)).toBe("/app/ficha/cliente/c1");
    expect(JSON.parse(ui.win.localStorage.getItem("alxor.sesion")!)).toEqual({
      token: "token-de-prueba",
      usuario: { id: "u1", nombre: "Ana" },
      empresa: { id: "e1", nombre: "Empresa Demo", rolCodigo: "propietario" },
    });
    expect(ui.modalAbierto()).toBe(false);

    ui.responder("/contabilidad/subcuentas", { cuerpo: [{ terceroId: "c1", cuentaCodigo: "43000077" }] });
    const antes = pedidas("/clientes/buscar");
    avisar({ tipo: "alxor.ficha", accion: "guardada", mensaje: "Cliente guardado.", id: "c1" });
    await ui.esperar();

    expect(marco()).toBeNull();
    expect(ui.textoToast()).toBe("Cliente guardado.");
    expect(pedidas("/clientes/buscar")).toBe(antes + 1);
    expect(ui.doc.getElementById("lsRes")?.textContent).toContain("43000077");
    expect(ui.win.localStorage.getItem("alxor.sesion")).toBe('{"token":"de-la-app-react"}');
  });

  it("cada albarán del pedido de venta abre su carta de porte, ya rellena, y al guardarla se sigue en el pedido", async () => {
    ui.responder("/pedidos-venta/pv1", { cuerpo: { id: "pv1", numeroCompleto: "PV2026/00001", clienteNombre: "Frutas Levante SL", estado: "Servido", total: 121, facturaIds: [], lineas: [] } });
    ui.responder("/pedidos-venta/pv1/albaranes", { cuerpo: [{ id: "a1", numeroCompleto: "AV2026/00007", fecha: "2026-12-22", lineas: [{}, {}] }] });
    await ui.win.eval('verPedidoVenta("pv1")');
    await ui.esperar();
    (ui.doc.querySelector("button[title='Carta de porte de este albarán']") as HTMLButtonElement).click();
    expect(ruta(marco()!)).toBe("/app/ficha/carta-porte/nuevo?albaran=a1");
    expect(marco()!.title).toBe("Carta de porte");
    avisar({ tipo: "alxor.ficha", accion: "guardada", mensaje: "Carta de porte CP2026/00001 creada." });
    await ui.esperar();
    expect(marco()).toBeNull();
    expect(ui.textoToast()).toBe("Carta de porte CP2026/00001 creada.");
    expect(ui.tituloModal()).toBe("Pedido de venta PV2026/00001");
  });

  it("«+ Nuevo proveedor» abre el alta; con la lista en «Acreedores» nace como acreedor", async () => {
    ui.win.ir("proveedores");
    await ui.esperar();
    ui.boton("+ Nuevo proveedor").click();
    await ui.esperar();
    expect(ruta(marco()!)).toBe("/app/ficha/proveedor/nuevo");
    avisar({ tipo: "alxor.ficha", accion: "cerrada" });
    expect(marco()).toBeNull();
    expect(ui.win.localStorage.getItem("alxor.sesion")).toBeNull();

    (ui.doc.getElementById("lf_pv_clase") as HTMLSelectElement).value = "acreedor";
    ui.boton("+ Nuevo proveedor").click();
    await ui.esperar();
    expect(ruta(marco()!)).toBe("/app/ficha/proveedor/nuevo?acreedor=1");
  });

  it("ignora los mensajes de otro origen o de otra ventana, y solo refresca si algo cambió", async () => {
    ui.win.ir("proveedores");
    await ui.esperar();
    ui.win.editarProveedor("p1");
    expect(ruta(marco()!)).toBe("/app/ficha/proveedor/p1");

    avisar({ tipo: "alxor.ficha", accion: "cerrada" }, { origen: "https://otro.example" });
    avisar({ tipo: "alxor.ficha", accion: "cerrada" }, { fuente: ui.win });
    avisar({ tipo: "otra.cosa", accion: "cerrada" });
    expect(marco()).not.toBeNull();

    const antes = pedidas("/proveedores/buscar");
    avisar({ tipo: "alxor.ficha", accion: "cerrada" });
    await ui.esperar();
    expect(marco()).toBeNull();
    expect(pedidas("/proveedores/buscar")).toBe(antes);

    ui.win.editarProveedor("p1");
    avisar({ tipo: "alxor.ficha", accion: "cambio" });
    expect(marco()).not.toBeNull();
    avisar({ tipo: "alxor.ficha", accion: "cerrada" });
    await ui.esperar();
    expect(pedidas("/proveedores/buscar")).toBe(antes + 1);
  });

  it("si la ficha no tiene sesión se cierra y lo dice", async () => {
    ui.win.editarCliente("c1");
    avisar({ tipo: "alxor.ficha", accion: "sin-sesion" });
    await ui.esperar();
    expect(marco()).toBeNull();
    expect(ui.textoToast()).toMatch(/sesión ha caducado/);
  });

  it("⌘K «Nuevo cliente» va a Clientes y abre el alta", async () => {
    ui.ejecutar('cmdkAcciones().find(x=>x.label==="Nuevo cliente").go()');
    await ui.esperar();
    expect(ruta(marco()!)).toBe("/app/ficha/cliente/nuevo");
  });
});
