import { useEffect, useMemo, useState } from "react";
import { BuscadorProveedor } from "../components/BuscadorProveedor";
import { ProveedorDocumento, useMaestrosCompra } from "../components/CabeceraCompra";
import { CamposDevolucionCompra, CamposNotasDevolucionCompra, CamposTransporteDevolucionCompra } from "../components/DatosDevolucionCompra";
import { Campo, ErrorFicha, Ficha } from "../components/Ficha";
import { LineasDevolucionCompra } from "../components/LineasDevolucionCompra";
import { useCampoSerie } from "../components/SelectorSerie";
import { api } from "../lib/cliente";
import { cuerpoDevolucionCompra, devolucionCompraVacia, faltaEnDevolucionCompra, MAXIMO_ALBARANES, usePorDevolver, type DevolucionCompra, type FormularioDevolucionCompra, type FuenteDeDevolucion } from "../lib/devolucionesCompra";
import type { Proveedor } from "../lib/tipos";

interface Props {
  /** Con qué se abre: ?albaranes= con uno o varios separados por comas, ?factura= con la que los cobra o ?proveedor=. */
  consulta: URLSearchParams;
  onHecha: (devolucion: DevolucionCompra) => void;
  onCerrar: () => void;
}

function fuenteDe(consulta: URLSearchParams): FuenteDeDevolucion | null {
  const albaranes = (consulta.get("albaranes") ?? "").split(",").filter(Boolean);
  const [facturaId, proveedorId] = [consulta.get("factura"), consulta.get("proveedor")];
  return albaranes.length > 0 ? { albaranes } : facturaId ? { facturaId } : proveedorId ? { proveedorId } : null;
}

/** Una devolución a proveedor nueva: se parte de su mercancía recibida, y se indica cuánto se devuelve de cada artículo, por qué causa y cómo se compensa. */
export function NuevaDevolucionCompra({ consulta, onHecha, onCerrar }: Props) {
  const [fuente, setFuente] = useState<FuenteDeDevolucion | null>(() => fuenteDe(consulta));
  const [form, setForm] = useState<FormularioDevolucionCompra>(devolucionCompraVacia);
  const [texto, setTexto] = useState("");
  const [proveedor, setProveedor] = useState<Proveedor | null>(null);
  const [errorProveedor, setErrorProveedor] = useState("");
  const maestros = useMaestrosCompra(true);
  const { albaranes, error } = usePorDevolver(fuente, texto);
  const poner = (cambio: Partial<FormularioDevolucionCompra>) => setForm((f) => ({ ...f, ...cambio }));

  const deAlbaran = albaranes?.[0] ?? form.partes[0]?.albaran;
  const proveedorId = fuente?.proveedorId ?? deAlbaran?.proveedorId ?? null;
  useEffect(() => {
    if (!proveedorId || proveedor?.id === proveedorId) return;
    let vigente = true;
    api.get<Proveedor>(`/proveedores/${proveedorId}`).then((p) => vigente && setProveedor(p ?? null)).catch((e: Error) => vigente && setErrorProveedor(e.message));
    return () => { vigente = false; };
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [proveedorId]);
  const suyo = proveedor && proveedor.id === proveedorId ? proveedor : null;
  const numeracion = useCampoSerie("dp_serie", "DevolucionCompra", { terceroId: proveedorId });
  // Una devolución va en la moneda de sus albaranes.
  const divisa = form.partes[0]?.albaran.divisa ?? deAlbaran?.divisa ?? suyo?.divisa ?? "EUR";
  const enSuMoneda = useMemo(() => (albaranes ?? []).filter((a) => form.partes.length === 0 || a.divisa === form.partes[0].albaran.divisa), [albaranes, form.partes]);

  function otroProveedor() {
    setFuente(null);
    setProveedor(null);
    setTexto("");
    setErrorProveedor("");
    poner({ partes: [], sueltos: [] });
  }

  async function guardar() {
    const falta = fuente ? faltaEnDevolucionCompra(form) : "Selecciona el proveedor.";
    if (falta) throw new ErrorFicha(falta, "devolucion");
    onHecha(await api.post<DevolucionCompra>("/compras/devoluciones", { ...cuerpoDevolucionCompra(form), proveedorId, serie: numeracion.serie, enviar: form.sale }));
  }

  return (
    <Ficha titulo="Nueva devolución a proveedor" sigueAbierta textoGuardar={form.sale ? "Registrar con salida" : "Registrar devolución"} onCerrar={onCerrar} onGuardar={guardar} subtitulo={suyo && <span>{suyo.nombre}</span>}
      pestanas={[
        {
          id: "devolucion", titulo: "Devolución",
          contenido: (
            <>
              {(error || errorProveedor) && <p className="aviso error" role="alert">{error || errorProveedor}</p>}
              {!fuente ? (
                <div className="rejilla"><Campo etiqueta="Proveedor" id="dp_proveedor" ancho={4}><BuscadorProveedor id="dp_proveedor" autoFocus onElegir={(p) => { setProveedor(p); setFuente({ proveedorId: p.id }); }} /></Campo></div>
              ) : (
                <>
                  <ProveedorDocumento proveedor={{ id: proveedorId, nombre: suyo?.nombre ?? deAlbaran?.proveedorTexto ?? "…", codigo: suyo?.codigo }} onOtro={otroProveedor} />
                  <CamposDevolucionCompra form={form} poner={poner} maestros={maestros} serie={numeracion.campo} />
                  <h3 className="seccion-ficha">Mercancía recibida</h3>
                  {fuente.proveedorId ? (
                    <div className="acciones-lista filtros-lista">
                      <input className="buscador" type="search" aria-label="Buscar en la mercancía recibida" placeholder="Buscar" value={texto} onChange={(e) => setTexto(e.target.value)} />
                    </div>
                  ) : proveedorId && <p><button type="button" className="btn small secondary" onClick={() => setFuente({ proveedorId })}>Ver todos los albaranes del proveedor</button></p>}
                  {(albaranes?.length ?? 0) >= MAXIMO_ALBARANES && <p className="aviso" role="note">Se muestran los {MAXIMO_ALBARANES} albaranes más recientes. Utiliza el buscador para localizar los anteriores.</p>}
                  {albaranes ? <LineasDevolucionCompra albaranes={enSuMoneda} form={form} poner={poner} almacenes={maestros.almacenes} divisa={divisa} conSueltos={!!proveedorId} /> : !error && <p className="muted">Cargando…</p>}
                </>
              )}
            </>
          ),
        },
        { id: "transporte", titulo: "Transporte", contenido: <CamposTransporteDevolucionCompra form={form} poner={poner} maestros={maestros} /> },
        { id: "notas", titulo: "Notas", contenido: <CamposNotasDevolucionCompra form={form} poner={poner} /> },
      ]} />
  );
}
