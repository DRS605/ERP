import { useEffect, useMemo, useState } from "react";
import { useMaestrosVenta } from "../components/CabeceraVenta";
import { BuscarOrigenDevolucion } from "../components/BuscarOrigenDevolucion";
import { CamposDevolucion, CamposTextos, CamposTransporte } from "../components/DatosDevolucion";
import { Enlace } from "../components/Enlace";
import { Campo, ErrorFicha, Ficha } from "../components/Ficha";
import { LineasDevolucion } from "../components/LineasDevolucion";
import { api } from "../lib/cliente";
import {
  cuerpoDevolucionNueva, faltaEnDevolucion, formularioDevolucion, useDevolvible, useMotivosIncidencia, type DevolucionVenta, type FormularioDevolucion, type FuenteDevolvible,
} from "../lib/devolucionesVenta";
import { useSeriesDe } from "../lib/series";

interface Props {
  /** Con qué se abre: ?cliente=, ?albaran= o ?factura=, que también vale para un ticket. */
  consulta: URLSearchParams;
  onHecha: (devolucion: DevolucionVenta) => void;
  onCerrar: () => void;
}

const DE_LA_CONSULTA = { cliente: "clienteId", albaran: "albaranId", factura: "facturaId" } as const;
const deConsulta = (q: URLSearchParams): FuenteDevolvible[] =>
  (Object.keys(DE_LA_CONSULTA) as (keyof typeof DE_LA_CONSULTA)[]).flatMap((k) => { const id = q.get(k); return id ? [{ que: DE_LA_CONSULTA[k], id }] : []; }).slice(0, 1);

/** Lo que trae de vuelta un cliente: se busca por él o por el documento con el que salió, y se dice cuánto vuelve de cada cosa, por qué y adónde va. */
export function NuevaDevolucionVenta({ consulta, onHecha, onCerrar }: Props) {
  const [fuentes, setFuentes] = useState<FuenteDevolvible[]>(() => deConsulta(consulta));
  const [form, setForm] = useState<FormularioDevolucion>(formularioDevolucion);
  const [texto, setTexto] = useState("");
  const [motivos] = useMotivosIncidencia();
  const maestros = useMaestrosVenta(true);
  const series = useSeriesDe("DevolucionVenta", form.fecha);
  const { leido, error } = useDevolvible(fuentes, texto);
  const poner = (cambio: Partial<FormularioDevolucion>) => setForm((f) => ({ ...f, ...cambio }));
  // Solo hay un motivo que elegir cuando es de una clase; si solo hay uno, es ese.
  const unico = useMemo(() => { const suyos = motivos.filter((m) => m.activo && m.paraDevoluciones); return suyos.length === 1 ? suyos[0].id : ""; }, [motivos]);
  useEffect(() => { if (unico) setForm((f) => (f.motivoId ? f : { ...f, motivoId: unico })); }, [unico]);

  const deTodo = fuentes.some((f) => f.que === "clienteId");
  const empezarOtra = () => { setFuentes([]); setTexto(""); poner({ partes: [] }); };

  async function hacer() {
    const falta = fuentes.length === 0 ? "Busca de qué es lo que se devuelve." : faltaEnDevolucion(form, motivos);
    if (falta) throw new ErrorFicha(falta, "devolucion");
    onHecha(await api.post<DevolucionVenta>("/devoluciones-venta", cuerpoDevolucionNueva(form)));
  }

  return (
    <Ficha titulo="Nueva devolución" sigueAbierta textoGuardar={form.recibida ? "Recibir la devolución" : "Anunciar la devolución"} onCerrar={onCerrar} onGuardar={hacer} subtitulo={leido && <span>{leido.clienteNombre}</span>}
      pestanas={[
        {
          id: "devolucion", titulo: "Devolución",
          contenido: (
            <>
              {error && <p className="aviso error" role="alert">{error}</p>}
              {fuentes.length === 0 ? (
                <div className="rejilla"><Campo etiqueta="Cliente, o número de albarán, factura o ticket" id="dv_origen" ancho={4}><BuscarOrigenDevolucion id="dv_origen" onElegir={(f) => setFuentes([f])} /></Campo></div>
              ) : (
                <>
                  <p className="elegido-documento">
                    <span>Cliente</span> <strong>{leido?.clienteId ? <Enlace a={`/clientes/${leido.clienteId}`}>{leido.clienteNombre}</Enlace> : leido?.clienteNombre ?? "…"}</strong>
                    <button type="button" className="btn small ghost" onClick={empezarOtra}>Cambiar</button>
                    {!deTodo && leido?.clienteId && <button type="button" className="btn small ghost" onClick={() => setFuentes((antes) => [...antes, { que: "clienteId", id: leido.clienteId! }])}>Ver todo lo que se ha llevado</button>}
                  </p>
                  <CamposDevolucion form={form} poner={poner} motivos={motivos} almacenes={maestros.almacenes} series={series} />
                  <h3 className="seccion-ficha">Lo que se ha llevado</h3>
                  {deTodo && (
                    <div className="acciones-lista filtros-lista">
                      <input className="buscador" type="search" aria-label="Buscar en lo que se ha llevado" placeholder="Buscar" value={texto} onChange={(e) => setTexto(e.target.value)} />
                    </div>
                  )}
                  {leido?.hayMas && <p className="aviso" role="note">Se ha llevado más cosas de las que caben: busca el artículo o el número del documento.</p>}
                  {leido ? <LineasDevolucion devolvibles={leido.lineas} partes={form.partes} onCambio={(partes) => poner({ partes })} motivos={motivos} motivoId={form.motivoId} /> : !error && <p className="muted">Cargando…</p>}
                </>
              )}
            </>
          ),
        },
        { id: "transporte", titulo: "Transporte", contenido: <CamposTransporte form={form} poner={poner} transportistas={maestros.transportistas} /> },
        { id: "notas", titulo: "Notas", contenido: <CamposTextos form={form} poner={poner} /> },
      ]} />
  );
}
