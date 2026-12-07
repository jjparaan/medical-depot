// Customer-supplied values are untrusted: never let them add URI parameters (mailto: ?bcc=, tel: ;ext= ...).
const mailtoHref = (email: string) => `mailto:${encodeURIComponent(email).replace(/%40/g, '@')}`

export function PhoneContact({ phone }: { phone: string }) {
  const dialable = phone.replace(/[^\d+]/g, '')
  return dialable ? <a href={`tel:${dialable}`} className="tap-link">{phone}</a> : <span>{phone}</span>
}

export function EmailContact({ email }: { email: string }) {
  return <a href={mailtoHref(email)} className="tap-link">{email}</a>
}

export function ContactLinks({ phones, emails }: { phones: string[]; emails: string[] }) {
  return (
    <span className="row">
      {phones.map((phone) => <PhoneContact key={phone} phone={phone} />)}
      {emails.map((email) => <EmailContact key={email} email={email} />)}
    </span>
  )
}
