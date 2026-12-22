// A3c2a en la interfaz clásica: consumo interno desde los movimientos de stock, su lista con anulación, la cuenta de consumo
// de la familia y el documento en los pendientes de contabilizar.
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { cargarInterfazClasica, type InterfazClasica } from "../test/interfazClasica";

const CONSUMOS = [
  { id: "m1", fecha: "2026-12-10", articulo: "Guantes", unidad: "par", almacen: "General", lote: "L1", cantidad: 4, importe: 11, centroCoste: "CC01 · Taller", proyecto: null, motivo: "Reparación", anuladoEl: null },
  { id: "m2", fecha: "2026-12-09", articulo: "Guantes", unidad: "par", almacen: "General", lote: null, cantidad: 1, importe: 2.75, centroCoste: null, proyecto: "2026/1 · Nave 2", motivo: null, anuladoEl: "2026-12-12" },
];

describe("Interfaz clásica: consumo interno", () => {
  let ui: InterfazClasica;
  const campo = (id: string) => ui.doc.getElementById(id) as HTMLInputElement;
  const enviadas = (metodo: string, ruta: string) => ui.peticiones.filter((p) => p.metodo === metodo && p.url.startsWith(ruta));

  beforeEach(() => {
    ui = cargarInterfazClasica();
    ui.iniciarSesion();
    ui.responder("/inventario/almacenes", { cuerpo: [{ id: "a1", codigo: "GEN", nombre: "General" }] });
    ui.responder("/productos", { cuerpo: [{ id: "p1", nombre: "Guantes", seguimiento: "Ninguno" }] });
    ui.responder("/inventario/consumos/destinos", { cuerpo: { centros: [{ id: "c1", nombre: "CC01 · Taller" }], proyectos: [{ id: "o1", nombre: "2026/1 · Nave 2" }] } });
    ui.responder("/inventario/consumos", { cuerpo: CONSUMOS });
  });
  afterEach(() => ui.cerrar());

  it("registra el consumo con su centro de coste y dice por cuánto", async () => {
    ui.responder("/inventario/consumo", { cuerpo: { importe: 11 } });
    await ui.win.vInventario();
    await ui.win.modalMovimiento();
    await ui.esperar();
    expect(campo("mv_consumo").style.display).toBe("none");
    campo("mv_tipo").value = "consumo";
    ui.win.movTipo();
    expect(campo("mv_consumo").style.display).toBe("block");
    campo("mv_cant").value = "4";
    campo("mv_centro").value = "c1";
    campo("mv_motivo").value = "Reparación";
    await ui.win.guardarModal();
    await ui.esperar();
    expect(enviadas("POST", "/inventario/consumo")[0].cuerpo).toEqual({ productoId: "p1", almacenId: "a1", cantidad: 4, lote: null, motivo: "Reparación", centroCosteId: "c1", sinCentro: false, proyectoId: null });
    expect(ui.textoToast()).toContain("Consumo registrado por 11,00");
    expect(ui.errores).toEqual([]);
  });

  it("lista los consumos y anula el que sigue en pie", async () => {
    ui.win.confirm = () => true;
    ui.win.vInventario = vi.fn();
    ui.responder("/inventario/consumos/m1/anular", { cuerpo: {} });
    await ui.win.invConsumos();
    const texto = ui.doc.getElementById("modalBody")!.textContent!.replace(/\s+/g, " ");
    expect(texto).toContain("General · lote L1 · Reparación");
    expect(texto).toContain("Anulado el 12/12/2026");
    expect(ui.doc.querySelectorAll("button[onclick^=invAnularConsumo]")).toHaveLength(1);
    await ui.win.invAnularConsumo("m1");
    await ui.esperar();
    expect(enviadas("POST", "/inventario/consumos/m1/anular")).toHaveLength(1);
    expect(ui.win.vInventario).toHaveBeenCalled();
    expect(ui.errores).toEqual([]);
  });

  it("la familia guarda su cuenta de consumo", async () => {
    ui.responder("/familias/f1/cuentas", { cuerpo: { cuentas: [], heredadas: [] } });
    ui.responder("/contabilidad/cuentas-articulo", { cuerpo: [{ codigo: "602", nombre: "Compras de otros aprovisionamientos", enPlan: true }, { codigo: "610", nombre: "Variación", enPlan: true }] });
    ui.doc.body.insertAdjacentHTML("beforeend", '<div id="fa_cuentas"></div>');
    await ui.win.famCuentasCargar("f1");
    expect([...ui.doc.querySelectorAll("#fa_ctas_6 option")].map((o) => (o as HTMLOptionElement).value)).toEqual(["602"]);
    campo("fa_cta_Consumo").value = "602";
    await ui.win.famCuentasGuardar("f1");
    expect(enviadas("PUT", "/familias/f1/cuentas")[0].cuerpo).toEqual({ cuentas: [{ uso: "Consumo", tipoTercero: null, cuenta: "602" }] });
    expect(ui.errores).toEqual([]);
  });
});
