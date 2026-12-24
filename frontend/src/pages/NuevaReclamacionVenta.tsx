import { useMemo, useState } from "react";
import { BuscarOrigenDevolucion } from "../components/BuscarOrigenDevolucion";
import { CampoNotas, CamposReclamacion } from "../components/DatosReclamacion";
import { Enlace } from "../components/Enlace";
import { Campo, ErrorFicha, Ficha } from "../components/Ficha";
import { CampoSerie } from "../components/SelectorSerie";
import { LineasReclamacion } from "../components/LineasReclamacion";
import { api } from "../lib/cliente";
import { fuentesDeConsulta, useMotivosIncidencia, type FuenteDevolvible } from "../lib/devolucionesVenta";
import {
  cuerpoReclamacionNueva, faltaEnReclamacion, formularioReclamacion, plazoDe, useOpcionesReclamacion, type FormularioReclamacion, type LoReclamable, type ReclamacionVenta,
} from "../lib/reclamacionesVenta";
import { useSeriesElegibles } from "../lib/series";

interface Props {
  /** Con qué se abre: ?cliente=, ?albaran= o ?factura=, que también vale para un ticket. */
  consulta: URLSearchParams;
  onHecha: (reclamacion: ReclamacionVenta) => void;
  onCerrar: () => void;
}

/** Lo que reclama un cliente: se busca por él o por el documento del que se queja, y se apunta qué cuenta, quién lo lleva y para cuándo hay que contestarle. */
export function NuevaReclamacionVenta({ consulta, onHecha, onCerrar }: Props) {
  const [fuentes, setFuentes] = useState<FuenteDevolvible[]>(() => fuentesDeConsulta(consulta));
  const [form, setForm] = useState<FormularioReclamacion>(formularioReclamacion);
  /** Null: el que se da la empresa. */
  const [plazo, setPlazo] = useState<string | null>(null);
  const [leido, setLeido] = useState<LoReclamable | null>(null);
  const [motivos] = useMotivosIncidencia();
  const opciones = useOpcionesReclamacion();
  const poner = ({ contestarAntesDe, ...cambio }: Partial<FormularioReclamacion>) => {
    if (contestarAntesDe !== undefined) setPlazo(contestarAntesDe);
    setForm((f) => ({ ...f, ...cambio }));
  };
  const visto = useMemo(() => ({ ...form, contestarAntesDe: plazo ?? plazoDe(form.fecha, opciones?.diasParaContestar ?? 0) }), [form, plazo, opciones]);
  const cliente = leido?.clienteId ?? fuentes.find((f) => f.que === "clienteId")?.id ?? null;
  const elegibles = useSeriesElegibles("ReclamacionVenta", { terceroId: cliente });

  async function hacer() {
    const falta = fuentes.length === 0 ? "Busca quién reclama, o por qué documento." : faltaEnReclamacion(form);
    if (falta) throw new ErrorFicha(falta, "reclamacion");
    onHecha(await api.post<ReclamacionVenta>("/reclamaciones-venta", cuerpoReclamacionNueva(visto, cliente, plazo !== null)));
  }

  return (
    <Ficha titulo="Nueva reclamación" sigueAbierta textoGuardar="Apuntar la reclamación" onCerrar={onCerrar} onGuardar={hacer} subtitulo={leido && <span>{leido.clienteNombre}</span>}
      pestanas={[
        {
          id: "reclamacion", titulo: "Reclamación",
          contenido: fuentes.length === 0 ? (
            <div className="rejilla"><Campo etiqueta="Cliente, o número de albarán, factura o ticket" id="rv_origen" ancho={4}><BuscarOrigenDevolucion id="rv_origen" onElegir={(f) => setFuentes([f])} /></Campo></div>
          ) : (
            <>
              <p className="elegido-documento">
                <span>Cliente</span> <strong>{leido?.clienteId ? <Enlace a={`/clientes/${leido.clienteId}`}>{leido.clienteNombre}</Enlace> : leido?.clienteNombre ?? "…"}</strong>
                <button type="button" className="btn small ghost" onClick={() => { setFuentes([]); setLeido(null); poner({ lineas: [] }); }}>Cambiar</button>
              </p>
              <CamposReclamacion form={visto} poner={poner} motivos={motivos} opciones={opciones} 
                serie={<CampoSerie id="rv_serie" elegibles={elegibles} valor={form.serie} onCambio={(serie) => poner({ serie })} />} />
              <h3 className="seccion-ficha">Qué reclama, si es por algo que se ha llevado</h3>
              <LineasReclamacion fuentes={fuentes} clienteId={cliente} form={form} poner={poner} motivos={motivos} onLeido={setLeido} />
            </>
          ),
        },
        { id: "notas", titulo: "Notas", contenido: <CampoNotas form={form} poner={poner} /> },
      ]} />
  );
}
