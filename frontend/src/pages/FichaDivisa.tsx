import { useCallback, useEffect, useState } from "react";
import { api } from "../lib/cliente";
import { nombreOrigenCambio, numeroCambio, type DivisaConCambio, type TipoCambio } from "../lib/divisas";
import { fecha } from "../lib/format";
import { useToast } from "../lib/toast";
import { Confirmacion } from "../components/BajaTercero";
import { DataTable, type Columna } from "../components/DataTable";
import { Ficha } from "../components/Ficha";
import { PonerCambio } from "../components/PonerCambio";

interface Props {
  divisa: DivisaConCambio;
  /** Puede poner y quitar tipos de cambio. */
  puede: boolean;
  onCerrar: () => void;
  onCambio: () => void;
}

/** Los tipos de cambio de una divisa, el más reciente primero. */
export function FichaDivisa({ divisa, puede, onCerrar, onCambio }: Props) {
  const toast = useToast();
  const [cambios, setCambios] = useState<TipoCambio[] | null>(null);
  const [error, setError] = useState("");
  const [poner, setPoner] = useState<TipoCambio | "nuevo" | null>(null);
  const [quitar, setQuitar] = useState<TipoCambio | null>(null);

  const cargar = useCallback(() => {
    api.get<TipoCambio[]>(`/tipos-cambio?divisa=${divisa.codigo}`).then((l) => setCambios(l ?? [])).catch((e: Error) => setError(e.message));
  }, [divisa.codigo]);
  useEffect(cargar, [cargar]);

  const hecho = (mensaje: string) => {
    toast(mensaje, "ok");
    setPoner(null);
    setQuitar(null);
    cargar();
    onCambio();
  };

  const columnas: Columna<TipoCambio>[] = [
    { clave: "fecha", titulo: "Fecha", valor: (c) => c.fecha, render: (c) => fecha(c.fecha) },
    { clave: "porEuro", titulo: `${divisa.codigo} por 1 €`, numerica: true, valor: (c) => c.porEuro, render: (c) => numeroCambio(c.porEuro) },
    { clave: "tasa", titulo: `Euros por 1 ${divisa.codigo}`, numerica: true, valor: (c) => c.tasaEur, render: (c) => numeroCambio(c.tasaEur) },
    { clave: "origen", titulo: "De dónde sale", filtro: "opciones", render: (c) => nombreOrigenCambio(c.origen) },
    ...(puede ? [{ clave: "acciones", titulo: "", render: (c: TipoCambio) => (
      <div className="botones-lineas" style={{ marginBottom: 0 }}>
        <button type="button" className="btn small terciario" onClick={() => setPoner(c)}>Cambiar</button>
        <button type="button" className="btn small terciario peligro" onClick={() => setQuitar(c)}>Quitar</button>
      </div>
    ) }] : []),
  ];

  const ultimo = cambios?.[0] ?? divisa.ultimo;
  return (
    <>
      <Ficha
        titulo={divisa.nombre}
        subtitulo={<><span className="mono">{divisa.codigo}</span>{ultimo && <span>· 1 € = {numeroCambio(ultimo.porEuro)} {divisa.codigo} el {fecha(ultimo.fecha)}</span>}</>}
        onGuardar={() => undefined}
        onCerrar={onCerrar}
        soloLectura
        acciones={puede ? <button type="button" className="btn small secondary" onClick={() => setPoner("nuevo")}>Nuevo tipo de cambio</button> : undefined}
        pestanas={[{
          id: "cambios",
          titulo: "Tipos de cambio",
          contenido: error ? <p className="aviso error" role="alert">{error}</p> : cambios === null ? <p className="vacio-ficha">Cargando…</p> : (
            <DataTable nombres={["tipo de cambio", "tipos de cambio"]} exportarComo={`cambios-${divisa.codigo}`} columnas={columnas} filas={cambios} claveFila={(c) => c.id} vacio="Aún no tiene ningún tipo de cambio." />
          ),
        }]}
      />
      {poner && <PonerCambio divisas={[divisa]} cambio={poner === "nuevo" ? undefined : poner} onCerrar={() => setPoner(null)} onGuardado={() => hecho("Tipo de cambio guardado.")} />}
      {quitar && (
        <Confirmacion titulo="Quitar el tipo de cambio" textoAceptar="Quitar" peligro onCancelar={() => setQuitar(null)}
          onAceptar={async () => { await api.del(`/tipos-cambio/${quitar.id}`); hecho("Tipo de cambio quitado."); }}>
          Se quita el del {fecha(quitar.fecha)}. Lo que ya se hizo con él no cambia.
        </Confirmacion>
      )}
    </>
  );
}
