import { useEffect, useMemo, useRef, useState } from "react";
import { useMaestrosVenta } from "../components/CabeceraVenta";
import { BuscarOrigenDevolucion } from "../components/BuscarOrigenDevolucion";
import { CamposDevolucion, CamposTextos, CamposTransporte } from "../components/DatosDevolucion";
import { Enlace } from "../components/Enlace";
import { Campo, ErrorFicha, Ficha } from "../components/Ficha";
import { CampoSerie } from "../components/SelectorSerie";
import { LineasDevolucion } from "../components/LineasDevolucion";
import { api } from "../lib/cliente";
import {
  cuerpoDevolucionNueva, faltaEnDevolucion, formularioDevolucion, fuentesDeConsulta, useDevolvible, useMotivosIncidencia, type DevolucionVenta, type FormularioDevolucion, type FuenteDevolvible,
} from "../lib/devolucionesVenta";
import { documentosPorQuitar, partesDeReclamacion, type ReclamacionVenta } from "../lib/reclamacionesVenta";
import { useSeriesElegibles } from "../lib/series";

interface Props {
  /** Con qué se abre: ?cliente=, ?albaran= o ?factura=, que también vale para un ticket, o ?reclamacion=, para compensarla. */
  consulta: URLSearchParams;
  onHecha: (devolucion: DevolucionVenta) => void;
  onCerrar: () => void;
}

/** Lo que trae de vuelta un cliente: se busca por él o por el documento con el que salió, y se dice cuánto vuelve de cada cosa, por qué y adónde va. */
export function NuevaDevolucionVenta({ consulta, onHecha, onCerrar }: Props) {
  const [fuentes, setFuentes] = useState<FuenteDevolvible[]>(() => fuentesDeConsulta(consulta));
  const [form, setForm] = useState<FormularioDevolucion>(formularioDevolucion);
  const [texto, setTexto] = useState("");
  const [motivos] = useMotivosIncidencia();
  const maestros = useMaestrosVenta(true);
  const { leido, error } = useDevolvible(fuentes, texto);
  const elegibles = useSeriesElegibles("DevolucionVenta", { terceroId: leido?.clienteId });
  const poner = (cambio: Partial<FormularioDevolucion>) => setForm((f) => ({ ...f, ...cambio }));
  // Solo hay un motivo que elegir cuando es de una clase; si solo hay uno, es ese.
  const unico = useMemo(() => { const suyos = motivos.filter((m) => m.activo && m.paraDevoluciones); return suyos.length === 1 ? suyos[0].id : ""; }, [motivos]);
  useEffect(() => { if (unico) setForm((f) => (f.motivoId ? f : { ...f, motivoId: unico })); }, [unico]);

  // La que compensa una reclamación lleva puesto lo que falta por quitarle de lo que paga.
  const deReclamacion = consulta.get("reclamacion");
  const [reclamacion, setReclamacion] = useState<ReclamacionVenta | null>(null);
  const [errorReclamacion, setErrorReclamacion] = useState("");
  const porPoner = useRef(false);
  useEffect(() => {
    if (!deReclamacion) return;
    let vigente = true;
    api.get<ReclamacionVenta>(`/reclamaciones-venta/${deReclamacion}`).then((r) => {
      if (!vigente) return;
      const suyos = documentosPorQuitar(r);
      if (suyos.length === 0) { setErrorReclamacion(`En la reclamación ${r.numeroCompleto} no falta nada por devolver.`); return; }
      porPoner.current = true;
      setReclamacion(r);
      setFuentes(suyos);
      setForm((f) => ({ ...f, motivoId: r.motivoId, explicacion: r.descripcion.slice(0, 500), referencia: r.referencia ?? "" }));
    }).catch((e: Error) => vigente && setErrorReclamacion(e.message));
    return () => { vigente = false; };
  }, [deReclamacion]);
  useEffect(() => {
    if (!porPoner.current || !reclamacion || !leido) return;
    porPoner.current = false;
    setForm((f) => ({ ...f, partes: partesDeReclamacion(reclamacion, leido.lineas) }));
  }, [reclamacion, leido]);

  const deTodo = fuentes.some((f) => f.que === "clienteId");
  const empezarOtra = () => { setFuentes([]); setTexto(""); poner({ partes: [] }); };

  async function hacer() {
    const falta = fuentes.length === 0 ? "Selecciona el documento de origen." : faltaEnDevolucion(form, motivos);
    if (falta) throw new ErrorFicha(falta, "devolucion");
    onHecha(await api.post<DevolucionVenta>("/devoluciones-venta", cuerpoDevolucionNueva(form, reclamacion?.id)));
  }

  return (
    <Ficha titulo="Nueva devolución" sigueAbierta textoGuardar={reclamacion?.esFalta ? "Eliminar no recibido" : form.recibida ? "Recibir la devolución" : "Registrar como pendiente de recibir"} onCerrar={onCerrar} onGuardar={hacer} subtitulo={leido && <span>{leido.clienteNombre}</span>}
      pestanas={[
        {
          id: "devolucion", titulo: "Devolución",
          contenido: (
            <>
              {error && <p className="aviso error" role="alert">{error}</p>}
              {errorReclamacion && <p className="aviso error" role="alert">{errorReclamacion}</p>}
              {fuentes.length === 0 ? !deReclamacion || errorReclamacion ? (
                <div className="rejilla"><Campo etiqueta="Cliente, o número de albarán, factura o ticket" id="dv_origen" ancho={4}><BuscarOrigenDevolucion id="dv_origen" onElegir={(f) => { setErrorReclamacion(""); setFuentes([f]); }} /></Campo></div>
              ) : <p className="muted">Cargando…</p> : (
                <>
                  <p className="elegido-documento">
                    <span>Cliente</span> <strong>{leido?.clienteId ? <Enlace a={`/clientes/${leido.clienteId}`}>{leido.clienteNombre}</Enlace> : leido?.clienteNombre ?? "…"}</strong>
                    {reclamacion ? <span>Compensa la reclamación <Enlace a={`/reclamaciones/${reclamacion.id}`} className="mono entero">{reclamacion.numeroCompleto}</Enlace></span>
                      : <button type="button" className="btn small ghost" onClick={empezarOtra}>Cambiar</button>}
                    {!deTodo && leido?.clienteId && <button type="button" className="btn small ghost" onClick={() => setFuentes((antes) => [...antes, { que: "clienteId", id: leido.clienteId! }])}>Ver todos los artículos entregados</button>}
                  </p>
                  <CamposDevolucion form={form} poner={poner} motivos={motivos} almacenes={maestros.almacenes} esFalta={reclamacion?.esFalta}
                    serie={<CampoSerie id="dv_serie" elegibles={elegibles} valor={form.serie} onCambio={(serie) => poner({ serie })} />} />
                  <h3 className="seccion-ficha">Artículos entregados</h3>
                  {deTodo && (
                    <div className="acciones-lista filtros-lista">
                      <input className="buscador" type="search" aria-label="Buscar en los artículos entregados" placeholder="Buscar" value={texto} onChange={(e) => setTexto(e.target.value)} />
                    </div>
                  )}
                  {leido?.hayMas && <p className="aviso" role="note">Demasiados resultados: busca por artículo o por número de documento.</p>}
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
