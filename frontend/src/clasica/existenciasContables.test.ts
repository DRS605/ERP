// A3c1 en la interfaz clásica: regularización de existencias desde Contabilidad, aviso al cerrar el ejercicio, valoración
// a una fecha y cuentas de existencias en la familia.
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { cargarInterfazClasica, type InterfazClasica } from "../test/interfazClasica";

const linea = (cuenta: string, nombre: string, cuentaVariacion: string, inicial: number, calculado: number) =>
  ({ cuenta, nombre, cuentaVariacion, nombreVariacion: "Variación", inicial, calculado, final: calculado, articulos: 1 });
const PREVISION = {
  fecha: "2026-11-30", metodo: "Pmp", inicial: 1000, final: 1550, impedimento: null as string | null, avisos: ["1 artículo sin coste: vale 0 (Muestra)."],
  lineas: [linea("300", "Mercaderías A", "610", 1000, 1400), linea("350", "Productos terminados A", "712", 0, 150)], articulos: [],
};
const HISTORICO = [
  { id: "r3", fecha: "2026-10-31", metodo: "Pmp", inicial: 0, final: 900, estado: "Anulada", asientoNumero: 14, anulacionNumero: 15 },
  { id: "r2", fecha: "2026-09-30", metodo: "Pmp", inicial: 0, final: 1000, estado: "Contabilizada", asientoNumero: 12, anulacionNumero: null },
];

describe("Interfaz clásica: existencias en la contabilidad", () => {
  let ui: InterfazClasica;
  const campo = (id: string) => ui.doc.getElementById(id) as HTMLInputElement;
  const texto = (id: string) => ui.doc.getElementById(id)!.textContent!.replace(/\s+/g, " ");
  const enviadas = (metodo: string, ruta: string) => ui.peticiones.filter((p) => p.metodo === metodo && p.url.startsWith(ruta));

  beforeEach(() => {
    ui = cargarInterfazClasica();
    ui.iniciarSesion();
    ui.win.vContabilidad = vi.fn();
    ui.responder("/contabilidad/existencias", (p) => (p.metodo === "POST" ? { cuerpo: { regularizacion: { asientoNumero: 40 } } } : { cuerpo: PREVISION }));
    ui.responder("/contabilidad/existencias/regularizaciones", { cuerpo: HISTORICO });
  });
  afterEach(() => ui.cerrar());

  it("propone el asiento, deja cambiar lo que queda y lo contabiliza", async () => {
    await ui.win.modalExistencias();
    await ui.esperar();
    expect(texto("ex_prev")).toContain("Valoradas por precio medio ponderado.");
    expect(texto("ex_prev")).toContain("Muestra");
    expect(campo("modalOk").textContent).toBe("Contabilizar");
    campo("ex_fin_1").value = "120.5";
    ui.win.exTotal();
    expect(texto("ex_total")).toContain("1520,50");
    await ui.win.guardarModal();
    await ui.esperar();
    expect(enviadas("POST", "/contabilidad/existencias")[0].cuerpo).toEqual({ fecha: "2026-11-30", ajustes: [{ cuenta: "350", final: 120.5 }] });
    expect(ui.textoToast()).toContain("asiento 40");
    expect(ui.errores).toEqual([]);
  });

  it("con un impedimento lo dice y no deja contabilizar; solo se anula la última", async () => {
    ui.responder("/contabilidad/existencias", { cuerpo: { ...PREVISION, impedimento: "El ejercicio 2026 está cerrado." } });
    ui.responder("/contabilidad/existencias/regularizaciones/r2/anular", { cuerpo: { regularizacion: { anulacionNumero: 41 } } });
    ui.win.confirm = () => true;
    await ui.win.modalExistencias();
    await ui.esperar();
    expect(texto("ex_prev")).toContain("El ejercicio 2026 está cerrado.");
    expect(campo("modalOk").style.display).toBe("none");
    expect(campo("ex_fin_0")).toBeNull();
    expect(ui.doc.querySelectorAll("#ex_hist button")).toHaveLength(1);
    await ui.win.exAnular("r2", "2026-09-30");
    await ui.esperar();
    expect(enviadas("POST", "/contabilidad/existencias/regularizaciones/r2/anular")).toHaveLength(1);
    expect(ui.textoToast()).toContain("Anulada con el asiento 41.");
    expect(ui.errores).toEqual([]);
  });

  it("al cerrar el ejercicio avisa si las existencias no están regularizadas", async () => {
    const preguntas: string[] = [];
    ui.win.confirm = (m?: string) => { preguntas.push(m ?? ""); return false; };
    await ui.win.cerrarEjercicio(2026);
    expect(preguntas[0]).toContain("Las existencias no están regularizadas a 31/12/2026");
    expect(ui.peticiones.some((p) => p.url.includes("fecha=2026-12-31"))).toBe(true);

    ui.responder("/contabilidad/existencias", { cuerpo: { ...PREVISION, lineas: [linea("300", "Mercaderías A", "610", 1400, 1400)] } });
    await ui.win.cerrarEjercicio(2026);
    expect(preguntas[1]).not.toContain("no están regularizadas");
    expect(enviadas("POST", "/contabilidad/cierre")).toHaveLength(0);
  });

  it("la valoración se puede pedir a una fecha", async () => {
    ui.responder("/inventario/valoracion", { cuerpo: { metodo: "Fifo", valorTotal: 10, fecha: "2026-12-21", lineas: [{ productoId: "a1", nombre: "Miel", cantidad: 5, costeUnitario: 2, valor: 10 }] } });
    ui.doc.body.insertAdjacentHTML("beforeend", '<div id="inv_stock"></div>');
    await ui.win.verValoracion();
    expect(campo("va_fecha").value).toBe("2026-12-21");
    campo("va_fecha").value = "2026-06-30";
    await ui.win.verValoracion();
    expect(ui.peticiones.some((p) => p.url === "/inventario/valoracion?fecha=2026-06-30")).toBe(true);
    expect(campo("va_fecha").value).toBe("2026-06-30");
    expect(ui.errores).toEqual([]);
  });

  it("la familia lleva sus cuentas de existencias y las guarda con las demás", async () => {
    ui.responder("/familias/f1/cuentas", { cuerpo: { cuentas: [{ uso: "Ventas", tipoTercero: null, cuenta: "700" }, { uso: "Existencias", tipoTercero: null, cuenta: "350" }], heredadas: [] } });
    ui.responder("/contabilidad/cuentas-articulo", { cuerpo: ["300", "350", "390", "610", "712", "700", "600"].map((codigo) => ({ codigo, nombre: "Cuenta " + codigo, enPlan: true })) });
    ui.doc.body.insertAdjacentHTML("beforeend", '<div id="fa_cuentas"></div>');
    await ui.win.famCuentasCargar("f1");
    expect(campo("fa_cta_Existencias").value).toBe("350");
    expect([...ui.doc.querySelectorAll<HTMLOptionElement>("#fa_ctas_3 option")].map((o) => o.value)).toEqual(["300", "350"]);
    expect([...ui.doc.querySelectorAll<HTMLOptionElement>("#fa_ctas_61 option")].map((o) => o.value)).toEqual(["610", "712"]);
    campo("fa_cta_VariacionExistencias").value = "712";
    await ui.win.famCuentasGuardar("f1");
    expect(enviadas("PUT", "/familias/f1/cuentas")[0].cuerpo).toEqual({
      cuentas: [{ uso: "Ventas", tipoTercero: null, cuenta: "700" }, { uso: "Existencias", tipoTercero: null, cuenta: "350" }, { uso: "VariacionExistencias", tipoTercero: null, cuenta: "712" }],
    });
  });
});
