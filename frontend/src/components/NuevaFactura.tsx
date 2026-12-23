import { useEffect, useMemo, useState } from "react";
import { useCargosDocumento } from "../lib/cargosVenta";
import { useCentrosCoste } from "../lib/centrosCoste";
import { api } from "../lib/cliente";
import { useImpuestos } from "../lib/impuestos";
import { ivaDelRegimen, useTiposIvaEmpresa } from "../lib/regimenIva";
import type { Actividad, Cliente, Opcion } from "../lib/tipos";
import { useToast } from "../lib/toast";
import { SelectorCentroCoste } from "./CentroCoste";
import { useControlRiesgo } from "./ControlRiesgo";
import { EditorLineasVenta, codigoIvaEfectivo, conIvaGeneral, cuerpoLinea, lineaNueva, lineasPorCalcular, lineasUtiles, type LineaVenta, type ProductoOpcion } from "./EditorLineasVenta";
import { Campo } from "./Ficha";
import { Modal } from "./Modal";

/** Una factura directa, sin albarán ni pedido. */
export function NuevaFactura({ onCerrar, onHecha }: { onCerrar: () => void; onHecha: (factura: { id: string } | undefined) => void }) {
  const toast = useToast();
  const riesgo = useControlRiesgo();
  const [clientes, setClientes] = useState<Cliente[]>([]);
  const [actividades, setActividades] = useState<Actividad[]>([]);
  const [productos, setProductos] = useState<ProductoOpcion[]>([]);
  const [comerciales, setComerciales] = useState<Opcion[]>([]);
  const [formasPago, setFormasPago] = useState<Opcion[]>([]);
  const { impuestos, general } = useImpuestos(true);
  const centros = useCentrosCoste(true);
  const [clienteId, setClienteId] = useState("");
  const [actividadId, setActividadId] = useState("");
  const [comercialId, setComercialId] = useState("");
  const [formaPagoId, setFormaPagoId] = useState("");
  const [centroCosteId, setCentroCosteId] = useState("");
  const [recargo, setRecargo] = useState(false);
  const [lineas, setLineas] = useState<LineaVenta[]>([lineaNueva(general)]);
  useEffect(() => setLineas((ls) => conIvaGeneral(ls, general)), [general]);
  useEffect(() => {
    const leer = <T,>(ruta: string, poner: (l: T[]) => void) => void api.get<T[]>(ruta).then((l) => poner(Array.isArray(l) ? l : [])).catch(() => undefined);
    leer("/clientes", setClientes);
    leer("/actividades/visibles?area=Ventas", setActividades);
    leer("/productos", setProductos);
    leer("/comerciales", setComerciales);
    leer("/formas-pago?uso=cobros", setFormasPago);
  }, []);

  // El recargo de equivalencia lo fija la ficha del cliente; sin él, se puede marcar a mano.
  const cliente = clientes.find((c) => c.id === clienteId);
  const recargoDeFicha = !!cliente?.recargoEquivalencia;
  const conRecargo = recargo || recargoDeFicha;

  // El régimen de IVA del cliente (intracomunitario, exportación, exento, ISP) fija el IVA de las líneas que llevarían cuota, igual que hará el servidor.
  const tiposIva = useTiposIvaEmpresa(true);
  const ivaRegimen = useMemo(() => ivaDelRegimen(cliente?.regimenIva, tiposIva), [cliente, tiposIva]);
  const cargos = useCargosDocumento({ clienteId, lineas: lineasPorCalcular(lineas, impuestos, ivaRegimen), esFactura: true, recargoEquivalencia: conRecargo });

  async function emitir() {
    if (!clienteId) throw new Error("Selecciona un cliente.");
    const utiles = lineasUtiles(lineas);
    if (utiles.length === 0) throw new Error("Añade al menos una línea.");
    const cuerpo = {
      clienteId,
      actividadNegocioId: actividadId || null,
      comercialId: comercialId || null,
      formaPagoId: formaPagoId || null,
      centroCosteId: centroCosteId || null,
      recargoEquivalencia: conRecargo,
      lineas: utiles.map((l) => cuerpoLinea(l, codigoIvaEfectivo(l.codigoIva, impuestos, ivaRegimen))),
      ...cargos.cuerpo(),
    };
    // Emitir pasa por el control de riesgo del cliente: puede avisar, bloquear o pasarla a contado.
    await riesgo.ejecutar((cabeceras) => api.post<{ id: string } | undefined>("/facturas", cuerpo, cabeceras), (f) => {
      toast("Factura emitida.", "ok");
      onHecha(f);
    });
  }

  const elegir = (id: string, etiqueta: string, valor: string, poner: (v: string) => void, vacio: string, opciones: Opcion[]) => (
    <Campo etiqueta={etiqueta} id={id} ancho={3}>
      <select id={id} value={valor} onChange={(e) => poner(e.target.value)}>
        <option value="">{vacio}</option>
        {opciones.map((o) => <option key={o.id} value={o.id}>{o.nombre}</option>)}
      </select>
    </Campo>
  );
  return (
    <>
      <Modal ancho={780} titulo="Nueva factura" onGuardar={emitir} onCerrar={onCerrar} textoGuardar="Emitir factura">
        <div className="rejilla">
          <Campo etiqueta="Cliente" id="f_cliente" ancho={3}>
            <select id="f_cliente" value={clienteId} onChange={(e) => setClienteId(e.target.value)}>
              <option value="">— Selecciona un cliente —</option>
              {clientes.map((c) => <option key={c.id} value={c.id} disabled={!!c.esPotencial}>{c.esPotencial ? `${c.nombre} (potencial: solo presupuestos)` : c.nombre}</option>)}
            </select>
          </Campo>
          {elegir("f_comercial", "Comercial", comercialId, setComercialId, "Sin comercial", comerciales)}
          {elegir("f_forma", "Forma de pago", formaPagoId, setFormaPagoId, "La del cliente", formasPago)}
          {actividades.length > 0 && elegir("f_actividad", "Actividad", actividadId, setActividadId, "Según el cliente", actividades)}
          {centros.length > 0 && (
            <Campo etiqueta="Centro de coste" id="f_centro" ancho={3}>
              <SelectorCentroCoste id="f_centro" centros={centros} valor={centroCosteId} onCambio={setCentroCosteId} vacio="Según los artículos" />
            </Campo>
          )}
        </div>
        <label className="casilla" title={recargoDeFicha ? "El cliente está en recargo de equivalencia según su ficha" : undefined}>
          <input id="f_recargo" type="checkbox" checked={conRecargo} disabled={recargoDeFicha} onChange={(e) => setRecargo(e.target.checked)} />
          Recargo de equivalencia (cliente minorista)
        </label>
        <EditorLineasVenta value={lineas} onChange={setLineas} productos={productos} impuestos={impuestos} clienteId={clienteId} ivaRegimen={ivaRegimen} conRecargo={conRecargo} cargos={cargos} />
      </Modal>
      {riesgo.dialogo}
    </>
  );
}
