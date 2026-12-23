// A7a en la interfaz clásica: lotes con caducidad y números de serie al entrar mercancía, al recibir un pedido y al terminar una orden.
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { cargarInterfazClasica, type InterfazClasica } from "../test/interfazClasica";

const PRODUCTOS = [{ id: "p1", nombre: "Zumo", seguimiento: "Lote" }, { id: "p2", nombre: "Báscula", seguimiento: "Serie" }, { id: "p3", nombre: "Guantes", seguimiento: "Ninguno" }];

describe("Interfaz clásica: lotes y caducidad", () => {
  let ui: InterfazClasica;
  const campo = (id: string) => ui.doc.getElementById(id) as HTMLInputElement;
  const enviada = (ruta: string) => ui.peticiones.filter((p) => p.metodo === "POST" && p.url.startsWith(ruta)).pop()?.cuerpo;
  const elegir = (id: string, valor: string) => {
    campo(id).value = valor;
    ui.win.movTipo();
  };
  const guardar = async () => {
    await ui.win.guardarModal();
    await ui.esperar();
  };

  beforeEach(() => {
    ui = cargarInterfazClasica();
    ui.iniciarSesion();
    ui.responder("/inventario/almacenes", { cuerpo: [{ id: "a1", codigo: "GEN", nombre: "General" }] });
    ui.responder("/productos", { cuerpo: PRODUCTOS });
    ui.responder("/inventario/consumos/destinos", { cuerpo: { centros: [], proyectos: [] } });
  });
  afterEach(() => ui.cerrar());

  it("una entrada lleva sus lotes con la caducidad o un número de serie por unidad", async () => {
    ui.responder("/inventario/entrada", { cuerpo: {} });
    await ui.win.vInventario();
    await ui.win.modalMovimiento();
    await ui.esperar();
    const caja = campo("mv_lotes_box");
    expect(caja.style.display).toBe("block");
    expect(campo("mv_lote_box").style.display).toBe("none");
    campo("mv_cant").value = "10";
    caja.querySelector("button")!.click();
    const [a, b] = [...caja.querySelectorAll<HTMLElement>(".lt-fila")];
    const poner = (fila: HTMLElement, codigo: string, cantidad: string, caducidad: string) => {
      fila.querySelector<HTMLInputElement>(".lt-cod")!.value = codigo;
      fila.querySelector<HTMLInputElement>(".lt-cant")!.value = cantidad;
      fila.querySelector<HTMLInputElement>(".lt-cad")!.value = caducidad;
    };
    poner(a, "Z-1", "6", "2027-03-05");
    poner(b, "Z-2", "4", "");
    await guardar();
    expect(enviada("/inventario/entrada")).toMatchObject({ productoId: "p1", cantidad: 10, lote: null, lotes: [{ codigo: "Z-1", cantidad: 6, caducidad: "2027-03-05" }, { codigo: "Z-2", cantidad: 4, caducidad: null }] });

    await ui.win.modalMovimiento();
    elegir("mv_prod", "p2");
    campo("mv_cant").value = "2";
    campo("mv_lotes_box").querySelector("textarea")!.value = "S1\n S2 ";
    await guardar();
    expect(enviada("/inventario/entrada")).toMatchObject({ productoId: "p2", lotes: [{ codigo: "S1" }, { codigo: "S2" }] });
    expect(ui.errores).toEqual([]);
  });

  it("una salida puede no decir el lote; un recuento, no", async () => {
    ui.responder("/inventario/salida", { cuerpo: {} });
    ui.win.alert = vi.fn();
    await ui.win.vInventario();
    await ui.win.modalMovimiento();
    await ui.esperar();
    elegir("mv_tipo", "ajuste");
    expect(campo("mv_lote_box").style.display).toBe("block");
    campo("mv_cant").value = "3";
    await guardar();
    expect(enviada("/inventario/ajuste")).toBeUndefined();
    expect(ui.win.alert).toHaveBeenCalledWith("Indica el lote.");
    elegir("mv_tipo", "salida");
    await guardar();
    expect(enviada("/inventario/salida")).toMatchObject({ productoId: "p1", cantidad: 3, lote: null });
    expect(ui.errores).toEqual([]);
  });

  it("al recibir un pedido cada línea trazada pide sus lotes y se avisa de lo que no ha entrado", async () => {
    const linea = (id: string, productoId: string, descripcion: string, pendienteRecibir: number) => ({ id, productoId, descripcion, pendienteRecibir, unidad: "ud", factorUnidad: 1 });
    ui.responder("/compras/pedidos/o1", { cuerpo: { id: "o1", lineas: [linea("l1", "p1", "Zumo", 6), linea("l3", "p3", "Guantes", 2)] } });
    ui.responder("/compras/pedidos/o1/recibir", { cuerpo: { avisos: ["«Guantes» no ha entrado en el almacén: no hay almacén."] } });
    ui.win.vPedidos = vi.fn();
    await ui.win.modalRecibir("o1");
    expect(ui.doc.querySelectorAll(".rec-lotes")).toHaveLength(1);
    ui.doc.querySelector<HTMLInputElement>(".rec-lotes .lt-cod")!.value = "Z-9";
    ui.doc.querySelector<HTMLInputElement>(".rec-lotes .lt-cad")!.value = "2027-05-01";
    await guardar();
    expect((enviada("/compras/pedidos/o1/recibir") as { lineas: unknown }).lineas).toEqual([
      { lineaPedidoId: "l1", cantidad: 6, lotes: [{ codigo: "Z-9", cantidad: null, caducidad: "2027-05-01" }] },
      { lineaPedidoId: "l3", cantidad: 2, lotes: [] },
    ]);
    expect(ui.textoToast()).toContain("«Guantes» no ha entrado");
    expect(ui.errores).toEqual([]);
  });

  it("terminar una orden propone su número como lote", async () => {
    ui.responder("/produccion/ordenes", { cuerpo: [{ id: "f1", numeroCompleto: "OF2026/0007", productoNombre: "Zumo", cantidad: 4, fecha: "2026-12-10", estado: "EnCurso", componentes: [] }] });
    ui.responder("/produccion/ordenes/f1/disponibilidad", { cuerpo: { completa: true, componentes: [], trazabilidad: "Lote", lotePropuesto: "OF2026/0007", vidaUtilDias: 60 } });
    ui.responder("/produccion/ordenes/f1/terminar", { cuerpo: {} });
    await ui.win.vProduccion();
    expect(ui.doc.body.textContent).toContain("OF2026/0007");
    await ui.win.modalTerminarOrden("f1");
    expect(ui.doc.querySelector<HTMLInputElement>("#to_lotes .lt-cod")!.value).toBe("OF2026/0007");
    campo("to_fecha").value = "2026-12-15";
    campo("to_otros").value = "12.5";
    await guardar();
    expect(enviada("/produccion/ordenes/f1/terminar")).toEqual({ fecha: "2026-12-15", lotes: [{ codigo: "OF2026/0007", cantidad: null, caducidad: null }], otrosCostes: 12.5 });
    expect(ui.errores).toEqual([]);
  });
});
