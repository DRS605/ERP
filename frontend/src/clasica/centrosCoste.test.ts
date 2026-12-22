// A3c2b en la interfaz clásica: el centro de coste por defecto de la familia, el que propone un consumo, a qué centros va una
// factura y los consumos en los informes por centro.
import { afterEach, beforeEach, describe, expect, it } from "vitest";
import { cargarInterfazClasica, type InterfazClasica } from "../test/interfazClasica";

const CENTROS = [{ id: "c1", codigo: "CC01", nombre: "Taller", activo: true }, { id: "c2", codigo: "CC02", nombre: "Campo", activo: true }];

describe("Interfaz clásica: centros de coste", () => {
  let ui: InterfazClasica;
  const campo = (id: string) => ui.doc.getElementById(id) as HTMLSelectElement;
  const enviadas = (metodo: string, ruta: string) => ui.peticiones.filter((p) => p.metodo === metodo && p.url.startsWith(ruta)).map((p) => p.cuerpo);
  const limpio = (e: Element | null) => (e?.textContent ?? "").replace(/\s+/g, " ").trim();

  beforeEach(() => {
    ui = cargarInterfazClasica();
    ui.iniciarSesion();
    ui.responder("/centros-coste", { cuerpo: CENTROS });
  });
  afterEach(() => ui.cerrar());

  it("la familia enseña el que hereda y guarda el suyo sin mandar las cuentas", async () => {
    ui.responder("/contabilidad/cuentas-articulo", { cuerpo: [] });
    ui.responder("/familias/f1/cuentas", { cuerpo: { cuentas: [{ uso: "Ventas", tipoTercero: null, cuenta: "700" }], heredadas: [], centroCosteId: null, centroCoste: null, centroHeredado: { id: "c1", texto: "CC01 · Taller", activo: true, origen: "Bebidas" } } });
    ui.doc.body.insertAdjacentHTML("beforeend", '<div id="fa_cuentas"></div>');
    await ui.win.famCuentasCargar("f1");
    expect(campo("fa_centro").selectedOptions[0].text).toBe("El de Bebidas (CC01 · Taller)");
    await ui.win.famCuentasGuardar("f1");
    expect(enviadas("PUT", "/familias/f1/cuentas")).toEqual([]);
    campo("fa_centro").value = "c2";
    await ui.win.famCuentasGuardar("f1");
    expect(enviadas("PUT", "/familias/f1/cuentas")).toEqual([{ centroCosteId: "c2" }]);
    expect(ui.errores).toEqual([]);
  });

  it("el consumo propone el centro del artículo, y elegir «Sin centro» lo dice al registrar", async () => {
    ui.responder("/inventario/almacenes", { cuerpo: [{ id: "a1", codigo: "GEN", nombre: "General" }] });
    ui.responder("/productos", { cuerpo: [{ id: "p1", nombre: "Guantes", seguimiento: "Ninguno" }] });
    ui.responder("/inventario/consumos/destinos", { cuerpo: { centros: [{ id: "c1", nombre: "CC01 · Taller" }], proyectos: [] } });
    ui.responder("/inventario/coste/p1", { cuerpo: { costeUnitario: 2, centroCosteId: "c1" } });
    ui.responder("/inventario/consumo", { cuerpo: { importe: 2 } });
    await ui.win.vInventario();
    await ui.win.modalMovimiento();
    await ui.esperar();
    campo("mv_tipo").value = "consumo";
    ui.win.movTipo();
    await ui.esperar();
    expect(campo("mv_centro").value).toBe("c1");
    campo("mv_centro").value = "";
    campo("mv_centro").dispatchEvent(new ui.win.Event("change", { bubbles: true }));
    campo("mv_cant").value = "1";
    await ui.win.guardarModal();
    await ui.esperar();
    expect(enviadas("POST", "/inventario/consumo")[0]).toMatchObject({ centroCosteId: null, sinCentro: true });
    expect(ui.errores).toEqual([]);
  });

  it("la factura enseña cuánto va a cada centro", async () => {
    ui.responder("/facturas/f1", { cuerpo: { id: "f1", numeroCompleto: "FA/1", tipo: "Ordinaria", estado: "Emitida", clienteNombre: "ACME", lineas: [], baseImponible: 400, cuotaIva: 84, total: 484,
      centrosCoste: [{ centroCosteId: "c1", centroCoste: "CC01 · Taller", base: 300 }, { centroCosteId: null, centroCoste: null, base: 100 }] } });
    await ui.win.abrirFactura("f1");
    await ui.esperar();
    expect(limpio(ui.doc.getElementById("modalBody"))).toContain("Centros de costeCC01 · Taller 300,00 €Sin centro 100,00 €");
    expect(ui.errores).toEqual([]);
  });

  it("los informes por centro llevan los consumos solo si los hay", () => {
    const informe = (consumos: number) => ({ totalIngresos: 0, totalGastos: 400, totalResultado: -400,
      filas: [{ codigo: "CC01", nombre: "Taller", ingresos: 0, gastos: 400, consumos: -consumos, resultado: consumos - 400 }, { codigo: "CC02", nombre: "Campo", ingresos: 0, gastos: 0, consumos, resultado: -consumos }] });
    const pintar = (h: string) => { const d = ui.doc.createElement("div"); d.innerHTML = h; return d; };
    const con = pintar(ui.win.panelResultadoCentro(informe(30)));
    expect([...con.querySelectorAll("th")].map(limpio)).toEqual(["Centro", "Ingresos", "Gastos", "Consumos", "Resultado"]);
    expect([...con.querySelectorAll("tr")].map((t) => t.children.length)).toEqual([5, 5, 5, 5]);
    expect(limpio(con)).toContain("No cambia el total de la empresa.");
    expect(limpio(pintar(ui.win.panelResultadoCentro(informe(0))))).not.toContain("Consumos");
    const pvr = pintar(ui.win.panelPresupuestoCentro({ ejercicio: 2026, totalPresupuesto: 500, totalReal: 370, totalDesviacion: -130, filas: [{ codigo: "CC01", nombre: "Taller", presupuesto: 500, consumos: -30, real: 370, desviacion: -130, desviacionPct: -26 }] }));
    expect([...pvr.querySelectorAll("tr")].map((t) => t.children.length)).toEqual([6, 6, 6]);
  });
});
