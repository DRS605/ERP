import { useEffect, useState } from "react";
import { api } from "../lib/cliente";

export type RolTercero = "cliente" | "proveedor" | "acreedor" | "agricultor" | "comercial" | "transportista";

/** Una ficha que comparte NIF (y razón social) con la que se edita. */
export interface RolSujeto {
  rol: RolTercero;
  id: string;
  codigo: string | null;
  nombre: string;
  nombreComercial: string | null;
  activo: boolean;
}

/** Respuesta de GET /sujetos/identificar. */
export interface Identificacion {
  valido: boolean;
  mensaje: string | null;
  tipoPersona: "Fisica" | "Juridica" | null;
  tipoIdentificador: string | null;
  identificador: string | null;
  paisEmisor: string | null;
  sujeto: { id: string; nombreCompleto: string } | null;
  roles: RolSujeto[];
}

/** Países de uso habitual (código ISO del domicilio). El de la ficha se añade si no está. */
export const PAISES: { codigo: string; nombre: string }[] = [
  { codigo: "ES", nombre: "España" },
  { codigo: "PT", nombre: "Portugal" },
  { codigo: "FR", nombre: "Francia" },
  { codigo: "DE", nombre: "Alemania" },
  { codigo: "IT", nombre: "Italia" },
  { codigo: "NL", nombre: "Países Bajos" },
  { codigo: "BE", nombre: "Bélgica" },
  { codigo: "LU", nombre: "Luxemburgo" },
  { codigo: "IE", nombre: "Irlanda" },
  { codigo: "AT", nombre: "Austria" },
  { codigo: "DK", nombre: "Dinamarca" },
  { codigo: "SE", nombre: "Suecia" },
  { codigo: "FI", nombre: "Finlandia" },
  { codigo: "PL", nombre: "Polonia" },
  { codigo: "CZ", nombre: "Chequia" },
  { codigo: "SK", nombre: "Eslovaquia" },
  { codigo: "HU", nombre: "Hungría" },
  { codigo: "RO", nombre: "Rumanía" },
  { codigo: "BG", nombre: "Bulgaria" },
  { codigo: "GR", nombre: "Grecia" },
  { codigo: "HR", nombre: "Croacia" },
  { codigo: "SI", nombre: "Eslovenia" },
  { codigo: "LT", nombre: "Lituania" },
  { codigo: "LV", nombre: "Letonia" },
  { codigo: "EE", nombre: "Estonia" },
  { codigo: "CY", nombre: "Chipre" },
  { codigo: "MT", nombre: "Malta" },
  { codigo: "GB", nombre: "Reino Unido" },
  { codigo: "XI", nombre: "Irlanda del Norte" },
  { codigo: "CH", nombre: "Suiza" },
  { codigo: "NO", nombre: "Noruega" },
  { codigo: "AD", nombre: "Andorra" },
  { codigo: "MA", nombre: "Marruecos" },
  { codigo: "US", nombre: "Estados Unidos" },
  { codigo: "CA", nombre: "Canadá" },
  { codigo: "MX", nombre: "México" },
  { codigo: "BR", nombre: "Brasil" },
  { codigo: "AR", nombre: "Argentina" },
  { codigo: "CL", nombre: "Chile" },
  { codigo: "CO", nombre: "Colombia" },
  { codigo: "PE", nombre: "Perú" },
  { codigo: "ZA", nombre: "Sudáfrica" },
  { codigo: "CN", nombre: "China" },
  { codigo: "JP", nombre: "Japón" },
  { codigo: "AE", nombre: "Emiratos Árabes Unidos" },
];

/** Selector de país del domicilio. */
export function SelectorPais({ id, valor, onCambio }: { id: string; valor: string; onCambio: (codigo: string) => void }) {
  const codigo = valor.trim().toUpperCase() || "ES";
  const opciones = PAISES.some((p) => p.codigo === codigo) ? PAISES : [...PAISES, { codigo, nombre: codigo }];
  return (
    <select id={id} value={codigo} onChange={(e) => onCambio(e.target.value)}>
      {opciones.map((p) => (
        <option key={p.codigo} value={p.codigo}>{p.nombre} ({p.codigo})</option>
      ))}
    </select>
  );
}

/**
 * Comprueba el NIF mientras se escribe (con una pausa breve): si es válido y si ya pertenece a otras
 * fichas del grupo. Devuelve null mientras no hay NIF ni NIF-IVA.
 */
export function useIdentificacion(nif: string, nifIva: string, pais: string, pausaMs = 300): Identificacion | null {
  const [resultado, setResultado] = useState<Identificacion | null>(null);

  useEffect(() => {
    if (!nif.trim() && !nifIva.trim()) {
      setResultado(null);
      return;
    }
    let vigente = true;
    const temporizador = setTimeout(() => {
      const q = new URLSearchParams({ nif: nif.trim(), nifIva: nifIva.trim(), pais: pais.trim() });
      api
        .get<Identificacion>(`/sujetos/identificar?${q.toString()}`)
        .then((r) => {
          if (vigente) setResultado(r);
        })
        .catch(() => {
          if (vigente) setResultado(null);
        });
    }, pausaMs);
    return () => {
      vigente = false;
      clearTimeout(temporizador);
    };
  }, [nif, nifIva, pais, pausaMs]);

  return resultado;
}

const ETIQUETA_ROL: Record<RolTercero, string> = { cliente: "cliente", proveedor: "proveedor", acreedor: "acreedor", agricultor: "agricultor", comercial: "comercial", transportista: "transportista" };

function describir(r: RolSujeto) {
  const nombre = r.nombreComercial ? ` (${r.nombreComercial})` : "";
  return `${ETIQUETA_ROL[r.rol] ?? r.rol} ${r.codigo ?? ""}`.trim() + nombre;
}

interface AvisoProps {
  identificacion: Identificacion | null;
  /** Id de la ficha que se edita (no se cuenta como «otra» ficha). */
  idFicha?: string;
  nombre: string;
  onUsarNombre: (nombre: string) => void;
}

/**
 * Aviso de identidad compartida: si el NIF ya es de otras fichas (otro cliente, un proveedor…), dice
 * cuáles y que la razón social es común a todas; ofrece usar la que ya tiene.
 */
export function AvisoIdentidad({ identificacion, idFicha, nombre, onUsarNombre }: AvisoProps) {
  if (!identificacion?.valido || !identificacion.sujeto) return null;
  const otras = identificacion.roles.filter((r) => r.id !== idFicha);
  if (otras.length === 0) return null;

  const razon = identificacion.sujeto.nombreCompleto;
  const distinta = nombre.trim() !== razon;
  return (
    <div className="aviso" role="status">
      <span>
        Este NIF ya está en {otras.map(describir).join(", ")}. La razón social «{razon}» es común a todas sus fichas: si la cambias aquí, cambia en todas.
      </span>
      {distinta && (
        <button type="button" className="btn small secondary" onClick={() => onUsarNombre(razon)}>
          Usar «{razon}»
        </button>
      )}
    </div>
  );
}

/** Pestaña en la que está el campo al que se refiere un error del servidor. */
export function pestanaDeError(mensaje: string, porDefecto = "datos"): string {
  const m = mensaje.toLowerCase();
  if (m.startsWith("persona de contacto")) return "personas";
  if (m.startsWith("dirección")) return "direcciones";
  if (m.includes("iban") || m.includes("mandato") || m.includes("bic") || m.startsWith("cuenta") || m.startsWith("la cuenta") || m.includes("predeterminada para")) return "bancos";
  if (m.includes("dir3") || m.includes("irpf") || m.includes("retención") || m.includes("recargo")
    || m.includes("régimen de iva") || m.includes("intracomunitario") || m.includes("exportación") || m.includes("importación") || m.includes("347")
    || m.includes("criterio de caja") || m.includes("reagp") || m.includes("tipo de iva")) return "fiscal";
  if (m.includes("código postal") || m.includes("provincia")) return "datos";
  if (m.includes("email") || m.includes("correo") || m.includes("teléfono") || m.includes("móvil") || m.includes("fax") || m.includes("web")) return "contacto";
  if (m.includes("observaciones")) return "notas";
  if (m.includes("riesgo") || m.includes("tarifa") || m.includes("comercial") || m.includes("forma de pago") || m.includes("zona") || m.includes("transportista")
    || m.includes("pronto pago") || m.includes("portes") || m.includes("incoterm") || m.includes("plazo de entrega") || m.includes("pedido mínimo")) return "comercial";
  return porDefecto;
}
