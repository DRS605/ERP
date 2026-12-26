import { useEffect, useState } from "react";
import { AdjuntosPorSubir } from "../components/Adjuntos";
import { useMaestrosCompra } from "../components/CabeceraCompra";
import { CamposDua, impuestosDeImportacion, useFacturasDeDua } from "../components/DatosDua";
import { Campo, ErrorFicha, Ficha } from "../components/Ficha";
import { useCuentasDeCompra } from "../components/LineasFacturaCompra";
import { useCampoSerie } from "../components/SelectorSerie";
import { api } from "../lib/cliente";
import { cuerpoAdjuntoFactura, TIPOS_ADJUNTO_FACTURA, type FacturaCompra, type FacturaCompraAbierta, type FacturaCompraPrevista } from "../lib/facturasCompra";
import { conFacturas, conLoHabitual, cuerpoDua, deAnterior, duaPorCalcular, duaVacio, faltaEnDua, type ClaseDua, type FormularioDua } from "../lib/importaciones";
import { useImpuestos } from "../lib/impuestos";
import { usePrevisto } from "../lib/previsto";
import { useToast } from "../lib/toast";

interface Props {
  /** Con qué se abre: ?facturas= con las que despacha, separadas por comas, ?rectifica= o ?complementa= con la declaración a la que corresponde. */
  consulta: URLSearchParams;
  onHecho: (dua: FacturaCompra) => void;
  onCerrar: () => void;
}

/** Una declaración aduanera nueva: las facturas que despacha, sus aranceles y su IVA a la importación. */
export function NuevoDua({ consulta, onHecho, onCerrar }: Props) {
  const toast = useToast();
  const { impuestos, general } = useImpuestos(true);
  const maestros = useMaestrosCompra(true);
  const plan = useCuentasDeCompra(true);
  const [form, setForm] = useState<FormularioDua | null>(null);
  const [ficheros, setFicheros] = useState<File[]>([]);
  const [error, setError] = useState("");
  const { inicio, empezar, cambiar } = useFacturasDeDua((cambio) => setForm((x) => x && (typeof cambio === "function" ? cambio(x) : cambio)), impuestosDeImportacion(impuestos)[0]?.codigo ?? general);
  const numeracion = useCampoSerie("dua_serie", "FacturaCompra", { terceroId: form?.representante?.id, centroId: form?.centroCosteId });

  useEffect(() => {
    let vigente = true;
    const facturas = (consulta.get("facturas") ?? "").split(",").filter(Boolean);
    const clase: ClaseDua = consulta.get("rectifica") ? "Rectificacion" : consulta.get("complementa") ? "Complementaria" : "Importacion";
    const suya = consulta.get("rectifica") ?? consulta.get("complementa");
    Promise.all([empezar(facturas), suya ? api.get<FacturaCompraAbierta>(`/compras/facturas/${suya}`) : null])
      .then(([ahora, anterior]) => {
        if (!vigente) return;
        const vacio = conLoHabitual(duaVacio(clase), ahora);
        setForm(anterior?.factura.dua ? deAnterior(vacio, anterior.factura, general) : conFacturas(vacio, null, ahora, general));
      }).catch((e: Error) => { if (vigente) { setError(e.message); setForm(duaVacio(clase)); } });
    return () => { vigente = false; };
    // Se abre una vez con lo que trae la dirección.
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, []);

  const previsto = usePrevisto<FacturaCompraPrevista>("/compras/facturas/calcular", form && duaPorCalcular(form), (p) => Array.isArray(p?.factura?.desglose));

  async function guardar() {
    const falta = form && faltaEnDua(form);
    if (!form || falta) throw new ErrorFicha(falta ?? "Cargando…", "declaracion");
    const dua = await api.post<FacturaCompra>("/compras/facturas", { ...cuerpoDua(form), serie: numeracion.serie });
    for (const f of ficheros) {
      await cuerpoAdjuntoFactura(f).then((cuerpo) => api.post(`/compras/facturas/${dua.id}/adjuntos`, cuerpo)).catch((e: Error) => toast(`${f.name}: ${e.message}`, "err"));
    }
    onHecho(dua);
  }

  return (
    <Ficha titulo="Nueva declaración de importación" sigueAbierta textoGuardar="Registrar declaración" onCerrar={onCerrar} onGuardar={guardar}
      pestanas={[
        {
          id: "declaracion", titulo: "Declaración",
          contenido: !form ? <p className="vacio-ficha">Cargando…</p> : (
            <>
              {error && <p className="aviso error" role="alert">{error}</p>}
              <CamposDua form={form} setForm={(cambio) => setForm((x) => x && (typeof cambio === "function" ? cambio(x) : cambio))} inicio={inicio} onFacturas={cambiar} impuestos={impuestos} centros={maestros.centros} formasPago={maestros.formasPago}
                plan={plan} prevista={previsto.prevista?.factura ?? null} alDia={previsto.alDia} serie={numeracion.campo} />
              {previsto.error && <p className="aviso error" role="alert">{previsto.error}</p>}
              {previsto.alDia && previsto.prevista?.avisos.map((a) => <p key={a} className="aviso" role="note">{a}</p>)}
            </>
          ),
        },
        { id: "documentos", titulo: "Documentos", contenido: <AdjuntosPorSubir ficheros={ficheros} tipos={TIPOS_ADJUNTO_FACTURA} textoAnadir="Adjuntar documento" onCambio={setFicheros} /> },
        {
          id: "notas", titulo: "Notas",
          contenido: form && <div className="rejilla"><Campo etiqueta="Notas internas" id="dua_notas" ancho={6}><textarea id="dua_notas" rows={5} value={form.notasInternas} onChange={(e) => setForm({ ...form, notasInternas: e.target.value })} /></Campo></div>,
        },
      ]} />
  );
}
