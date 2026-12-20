// T7a en la interfaz clásica: el maestro de formas de pago (Ajustes) lista código, medio, uso y vencimientos y se
// edita en la ficha React; los documentos ofrecen solo las formas de su uso (facturas: de cobro; gastos: de pago),
// y las remesas dicen por qué un cobro o un pago no va en su fichero (se cobra por transferencia, se paga por recibo…).
import { afterEach, beforeEach, describe, expect, it } from "vitest";
import { cargarInterfazClasica, type InterfazClasica } from "../test/interfazClasica";

const FORMAS = [
  { id: "f1", codigo: "01", nombre: "Recibo 30 días", medio: "Domiciliacion", uso: "Cobros", generaVencimiento: true, resumenPlazos: "30 días", registrarPagoAutomatico: false, activo: true },
  { id: "f2", codigo: "02", nombre: "Efectivo", medio: "Efectivo", uso: "Ambos", generaVencimiento: false, resumenPlazos: "Contado", registrarPagoAutomatico: true, activo: true },
  { id: "f3", codigo: "CF", nombre: "Confirming viejo", medio: "Confirming", uso: "Pagos", generaVencimiento: true, resumenPlazos: "90 días", registrarPagoAutomatico: false, activo: false },
];

describe("Interfaz clásica: formas de pago completas", () => {
  let ui: InterfazClasica;
  const marco = () => ui.doc.querySelector("iframe.ficha-react") as HTMLIFrameElement | null;
  const ruta = (fr: HTMLIFrameElement) => new URL(fr.src).pathname + new URL(fr.src).search;
  const pedidas = (prefijo: string) => ui.peticiones.filter((p) => p.metodo === "GET" && p.url.startsWith(prefijo)).map((p) => p.url);

  beforeEach(() => {
    ui = cargarInterfazClasica();
    ui.iniciarSesion();
    ui.responder("/formas-pago", { cuerpo: FORMAS });
    ui.responder("/series", { cuerpo: [] });
  });

  afterEach(() => {
    expect(ui.errores).toEqual([]);
    ui.cerrar();
  });

  it("Ajustes lista las formas con código, medio, uso y vencimientos, y se editan en la ficha React", async () => {
    ui.win.ir("ajustes");
    await ui.esperar();
    expect(pedidas("/formas-pago")).toContain("/formas-pago?inactivas=true");
    const fila = (codigo: string) => [...ui.doc.querySelectorAll("tr")].find((tr) => tr.querySelector("td.mono")?.textContent === codigo)!;
    expect(fila("01").textContent).toContain("Recibo domiciliado");
    expect(fila("01").textContent).toContain("Cobros");
    expect(fila("01").textContent).toContain("30 días");
    expect(fila("02").textContent).toContain("Se da por cobrado o pagado");
    expect(fila("CF").textContent).toContain("Inactiva");

    ui.boton("Editar", fila("01")).click();
    await ui.esperar();
    expect(ruta(marco()!)).toBe("/app/ficha/forma-pago/f1");
    expect(marco()!.title).toBe("Ficha de la forma de pago");

    const antes = pedidas("/formas-pago").length;
    ui.win.dispatchEvent(new ui.win.MessageEvent("message", {
      data: { tipo: "alxor.ficha", accion: "guardada", mensaje: "Forma de pago «Recibo 30 días» guardada.", id: "f1" },
      origin: ui.win.location.origin, source: marco()!.contentWindow as MessageEventSource,
    }));
    await ui.esperar();
    expect(marco()).toBeNull();
    expect(ui.textoToast()).toBe("Forma de pago «Recibo 30 días» guardada.");
    expect(pedidas("/formas-pago").length).toBeGreaterThan(antes);

    ui.boton("+ Nueva forma de pago").click();
    await ui.esperar();
    expect(ruta(marco()!)).toBe("/app/ficha/forma-pago/nuevo");
  });

  it("la remesa dice por qué un cobro o un pago no va en su fichero", async () => {
    ui.responder("/empresas/actual", { cuerpo: { iban: "ES9121000418450200051332", identificadorAcreedor: "ES12000B12345674" } });
    ui.responder("/tesoreria/cuentas-bancarias/opciones", { cuerpo: [] });
    ui.responder("/tesoreria/remesas", { cuerpo: [] });
    ui.responder("/tesoreria/remesas/vencimientos", {
      cuerpo: [{
        tipo: "Factura", documentoId: "fa1", numero: 1, totalPlazos: 1, referencia: "FA-1", clienteNombre: "ACME", fechaVencimiento: "2026-12-30", importe: 121, pendiente: 121,
        domiciliable: false, motivo: "se cobra por transferencia (forma de pago «Transferencia 30»), no con recibo domiciliado.", remesaId: null, remesaNumero: null,
      }],
    });
    const gasto = (id: string, extra: Record<string, unknown>) => ({
      gastoId: id, concepto: `Gasto ${id}`, numeroFacturaProveedor: null, proveedorId: "p1", proveedorNombre: "Envases SL", fechaGasto: "2026-12-01", vence: "2027-01-10",
      plazosPendientes: 1, totalPlazos: 1, vencido: false, pendiente: 100, iban: "ES79 2100 0813 6101 2345 6789", titular: null, bancoPagoId: null, bancoPago: null,
      pagable: true, motivo: null, transferible: true, motivoTransferencia: null, confirmable: true, motivoConfirming: null, bloqueado: false, medio: "NoIndicado", ...extra,
    });
    ui.responder("/tesoreria/pagos/pendientes", {
      cuerpo: [
        gasto("g1", { medio: "Transferencia", confirmable: false, motivoConfirming: "se le paga por transferencia (forma de pago «T30»), no por confirming." }),
        gasto("g2", { medio: "Domiciliacion", pagable: false, transferible: false, confirmable: false, motivo: "se paga por recibo domiciliado: lo carga el proveedor en la cuenta, no se le transfiere (forma de pago «Recibo 30»)." }),
        gasto("g3", { medio: "Confirming", transferible: false, motivoTransferencia: "se le paga por confirming (medio habitual del proveedor), no por transferencia." }),
      ],
    });
    ui.win.ir("remesas");
    await ui.esperar();

    const cobro = ui.doc.querySelector("input.rem_chk") as HTMLInputElement;
    expect(cobro.disabled).toBe(true);
    expect(cobro.closest("tr")!.querySelector("span[title^='se cobra por']")?.textContent).toBe("Se cobra por transferencia");
    const pago = (id: string) => (ui.doc.querySelector(`input.pag_chk[value='${id}']`) as HTMLInputElement).closest("tr")!;
    expect(pago("g1").querySelector("span[title*='no por confirming']")?.textContent).toBe("Solo transferencia");
    expect(pago("g2").querySelector("span[title^='se paga por recibo']")?.textContent).toBe("Se paga por recibo domiciliado");
    expect((ui.doc.querySelector("input.pag_chk[value='g2']") as HTMLInputElement).disabled).toBe(true);
    expect(pago("g3").querySelector("span[title*='medio habitual']")?.textContent).toBe("Solo confirming");
  });

  it("la factura ofrece las formas de cobro y el gasto las de pago", async () => {
    ui.responder("/clientes", { cuerpo: [] });
    ui.responder("/proveedores", { cuerpo: [] });
    ui.win.modalFactura();
    await ui.esperar();
    expect(pedidas("/formas-pago")).toContain("/formas-pago?uso=cobros");
    ui.win.cerrarModal?.();
    ui.win.modalGasto();
    await ui.esperar();
    expect(pedidas("/formas-pago")).toContain("/formas-pago?uso=pagos");
  });
});
