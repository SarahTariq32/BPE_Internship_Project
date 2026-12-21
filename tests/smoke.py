"""HTTP integration checks against a private, newly migrated LocalDB database."""
import datetime as dt
import http.cookiejar
import json
import os
import re
import subprocess
import time
import ssl
import sys
import urllib.error
import urllib.request
import uuid

BASE = sys.argv[1]
PASSWORD = os.environ["Demo__Password"]


class Session:
    def __init__(self, role=None, email=None):
        self.cookies = http.cookiejar.CookieJar()
        self.client = urllib.request.build_opener(
            urllib.request.HTTPCookieProcessor(self.cookies),
            urllib.request.HTTPSHandler(context=ssl._create_unverified_context()),
        )
        self.call("/auth/csrf", status=204)
        if email:
            self.call("/auth/register", {"email": email, "password": PASSWORD}, status=204)
        if role or email:
            self.call("/auth/login", {
                "email": email or f"{role.lower()}@internship.example",
                "password": PASSWORD,
            }, status=204)
            self.call("/auth/csrf", status=204)

    def call(self, path, body=None, status=200, headers=None, csrf=True):
        request_headers = {"Accept": "application/json", **(headers or {})}
        if csrf:
            token = next((cookie.value for cookie in self.cookies if cookie.name == "XSRF-TOKEN"), "")
            request_headers["X-XSRF-TOKEN"] = token
        data = body
        if isinstance(body, dict):
            data = json.dumps(body).encode()
            request_headers["Content-Type"] = "application/json"
        request = urllib.request.Request(BASE + "/api" + path, data=data, headers=request_headers)
        try:
            response = self.client.open(request, timeout=10)
        except urllib.error.HTTPError as error:
            response = error
        with response:
            actual = response.code
            raw = response.read()
            assert actual == status, f"{path} expected {status}, got {actual}: {raw[:350]}"
            return json.loads(raw) if raw and "json" in response.headers.get("Content-Type", "") else raw


def multipart(fields, upload):
    boundary = uuid.uuid4().hex
    chunks = []
    for name, value in fields.items():
        chunks.append(f'--{boundary}\r\nContent-Disposition: form-data; name="{name}"\r\n\r\n{value}\r\n'.encode())
    if upload:
        chunks.append(f'--{boundary}\r\nContent-Disposition: form-data; name="CV"; filename="candidate.pdf"\r\nContent-Type: application/pdf\r\n\r\n'.encode())
        chunks.append(b"%PDF-1.4\n1 0 obj\n<< /Type /Catalog >>\nendobj\n%%EOF\r\n")
    chunks.append(f"--{boundary}--\r\n".encode())
    return b"".join(chunks), {"Content-Type": f"multipart/form-data; boundary={boundary}"}


def now(days=0):
    return (dt.datetime.now(dt.UTC) + dt.timedelta(days=days)).replace(minute=0, second=0, microsecond=0).isoformat()


def check_fault(url):
    try:
        urllib.request.urlopen(url + "/api/opportunities", context=ssl._create_unverified_context(), timeout=20)
    except urllib.error.HTTPError as error:
        assert error.code == 500, error.code
        payload = json.load(error)
        assert payload["title"] == "We couldn't complete this action." and payload["traceId"]
        assert set(payload) <= {"title", "status", "type", "traceId"}
        print(payload["traceId"])
        return
    raise AssertionError("Expected a database error")


if len(sys.argv) > 2:
    if sys.argv[2] == "fault":
        check_fault(BASE)
    else:
        resumed = Session("HR")
        recovered = resumed.call("/applications")
        assert sum(row["stage"] == "Closed" for row in recovered["items"]) >= 3
        print("PASS closed applications persist after server restart")
    sys.exit(0)


def action(session, case, name, choice=None, notes=None, slot=None, at=None, status=204, version=None, override=None, ratings=None):
    version = version or session.call(f"/applications/{case}")["version"]
    findings = {"screening": {"Evidence quality and analytical ability": "Evidence reviewed."},
                "panel-feedback": {"Scenario explanation": "Clear and well supported."}}.get(name)
    return session.call(f"/applications/{case}/actions/{name}", {
        "version": version, "choice": choice, "notes": notes, "slotId": slot, "at": at, "findings": findings, "overrideReason": override, "ratings": ratings
    }, status)


def submit(opening_id, upload=True, submission_id=None, status=201, degree="Computer Science"):
    data, headers = multipart({
        "openingId": opening_id, "submissionId": submission_id or uuid.uuid4(),
        "name": "Fictional Candidate", "phone": "03000000000",
        "degree": degree, "semester": 6, "skills": "Analysis"
    }, upload)
    return candidate.call("/applications/", data, status, headers)["id"]


hr, manager, panel, authority = [Session(role) for role in ["HR", "HiringManager", "EvaluationPanel", "ApprovingAuthority"]]
candidate = Session(email="candidate@internship.example")
outsider = Session(email="  other+review@internship.example  ")
signup = Session()
weak = signup.call("/auth/register", {"email": "new@internship.example", "password": "weak"}, 400)
assert "Add an uppercase letter." in weak["errors"]["password"]
assert "Add a number." in weak["errors"]["password"]
assert "Add a symbol such as !." in weak["errors"]["password"]
duplicate = signup.call("/auth/register", {"email": "candidate@internship.example", "password": PASSWORD}, 400)
assert "use Sign in" in duplicate["errors"]["account"][0]
print("PASS registration trims email whitespace and explains password failures and existing-account recovery")
staff = manager.call("/opportunities/assignments")


def age_sql(query):
    compose = os.environ.get("BPE_SMOKE_COMPOSE_PROJECT")
    if compose:
        if not re.fullmatch(r"bpe-ci-[0-9]+-[0-9]+", compose) or BASE != "https://localhost:7448":
            raise ValueError("SQL fixture changes require the isolated Compose CI demo.")
        command = ["docker", "compose", "-p", compose, "exec", "-T", "sql", "sh", "-ec",
                   'SQLCMDPASSWORD="$MSSQL_SA_PASSWORD" exec /opt/mssql-tools18/bin/sqlcmd '
                   '-S localhost -U sa -C -b -d BpeDocker -I -Q "$1"', "test-fixture", query]
    else:
        db_name = re.search(r"Database=(BpeSmoke_[0-9a-f]+);", os.environ["ConnectionStrings__Portal"])[1]
        command = ["sqlcmd", "-S", r"(localdb)\MSSQLLocalDB", "-E", "-C", "-b",
                   "-d", db_name, "-I", "-Q", query]
    subprocess.run(command, check=True, capture_output=True)


def notices(session, case, kind):
    return [m for m in session.call("/inbox") if m["caseId"] == case and m["kind"] == kind]


def wait_for_notice(session, case, kind):
    for _ in range(32):
        messages = notices(session, case, kind)
        if messages:
            return messages[0]
        time.sleep(0.25)
    raise AssertionError(f"No {kind} message for case {case}")

def opening(ct1, clarification=True, second_reviewer=False):
    new = manager.call("/opportunities", {
        "title": "Independent assessment internship" if second_reviewer else "Assessment internship" if ct1 else "Portfolio internship" if clarification else "Strict portfolio internship", "description": "Support process documentation.",
        "degree": "Computer Science", "minimumSemester": 4, "skills": "Analysis", "documents": "CV",
        "screeningCriteria": "Evidence quality and analytical ability", "assessmentCriteria": "Scenario explanation",
        "requiresAssessment": ct1, "allowLate": False, "allowClarification": clarification, "deadline": now(7),
        "authorityId": staff["authorities"][0]["id"], "panelId": staff["panel"][0]["id"] if ct1 else None,
        "secondaryPanelId": staff["panel"][1]["id"] if second_reviewer else None
    }, 201)["id"]
    hr.call(f"/opportunities/{new}/publish", {}, 204)
    return new


def screen(case):
    action(hr, case, "completeness", "complete")
    checks = hr.call(f"/applications/{case}")
    assert checks["stage"] == "Eligibility" and checks["degreeMatches"] and checks["semesterMatches"]
    assert checks["eligibilityCheckedAt"] and any(e["action"] == "eligibility-check" for e in checks["events"])
    action(hr, case, "eligibility", "eligible", "Degree and semester verified.")
    action(hr, case, "screening", notes="Analytical ability: strong. Evidence quality: sufficient.")
    action(manager, case, "shortlist", "shortlist", "Evidence meets all screening criteria.")


def finish(case, selected=True):
    action(hr, case, "offer", notes="Premature offer", status=403)
    action(manager, case, "recommendation", "recommend", "Criteria met.")
    action(hr, case, "approval", "approve", "Wrong role", status=403)
    if case == first_route:
        age_sql(f"UPDATE Cases SET DueAt=DATEADD(minute,-1,SYSDATETIMEOFFSET()) WHERE Id={case}")
        wait_for_notice(authority, case, "approval-reminder")
        wait_for_notice(hr, case, "approval-overdue")
        assert authority.call(f"/applications/{case}")["stage"] == "Approval"
        assert not notices(candidate, case, "approval-reminder")
    action(authority, case, "approval", "approve" if selected else "decline", "Recommendation reviewed.")
    assert candidate.call(f"/applications/{case}")["outcome"] is None
    assert next(row for row in candidate.call("/applications")["items"] if row["id"] == case)["outcome"] is None
    if selected:
        action(hr, case, "offer", notes="We are pleased to offer you the internship.")
    action(hr, case, "close", status=403)
    if case == first_route:
        age_sql(f"UPDATE Cases SET DueAt=DATEADD(minute,-1,SYSDATETIMEOFFSET()) WHERE Id={case}")
        wait_for_notice(hr, case, "outcome-notification-overdue")
        assert not notices(candidate, case, "final")
    previous = hr.call(f"/applications/{case}")["version"]
    action(hr, case, "notify")
    action(hr, case, "notify", status=403, version=previous)
    action(hr, case, "close")
    final = candidate.call(f"/applications/{case}")
    assert final["stage"] == "Closed"
    assert final["outcome"] == ("Selected" if selected else "Rejected")
    assert all(event["notes"] is None for event in final["events"])
    messages = [m for m in candidate.call("/inbox") if m["caseId"] == case and m["kind"] == "final"]
    assert len(messages) == 1
    candidate.call(f'/inbox/{messages[0]["id"]}/read', {}, 204)
    return final


ct2 = opening(False)
submission = uuid.uuid4()
case = submit(ct2, False, submission)
first_route = case
assert submit(ct2, False, submission, 200) == case
obsolete = hr.call(f"/applications/{case}")["version"]
hr.call(f"/applications/{case}/actions/permission", {"version": obsolete, "choice": "permit"}, 400, csrf=False)
action(hr, case, "permission", "permit")
action(hr, case, "completeness", "complete", status=400)
action(hr, case, "completeness", "clarify", "Please upload your CV.", status=409, version=obsolete)
action(hr, case, "completeness", "clarify", "Please upload your CV.")
assert candidate.call(f"/applications/{case}")["dueAt"]
assert "PKT" in notices(candidate, case, "clarification")[0]["text"]
data, headers = multipart({"version": candidate.call(f"/applications/{case}")["version"],
    "name": "Fictional Candidate", "phone": "03000000000", "degree": "Computer Science",
    "semester": 6, "skills": "Analysis"}, True)
candidate.call(f"/applications/{case}/correction", data, 204, headers)
document_id = candidate.call(f"/applications/{case}")["documents"][0]["id"]
outsider.call(f"/applications/{case}", status=404)
outsider.call(f"/applications/{case}/documents/{document_id}", status=404)
assert candidate.call(f"/applications/{case}/documents/{document_id}").startswith(b"%PDF-")
screen(case)
assert finish(case)["slots"] == []
print("PASS CT2, correction, stale decision, CSRF, access isolation, offer and closure")

ct1 = opening(True)
interview = submit(ct1)
action(hr, interview, "permission", "permit")
screen(interview)
for offset, available in [(1, False), (2, True)]:
    action(hr, interview, "propose-slot", notes="Interview room", at=now(offset))
    slot = hr.call(f"/applications/{interview}")["slots"][-1]["id"]
    action(candidate, interview, "slot-response", "available" if available else "unavailable", slot=slot)
    if available:
        age_sql(f"UPDATE Slots SET ProposedAt=DATEADD(day,-5,SYSDATETIMEOFFSET()) WHERE Id={slot}")
        wait_for_notice(panel, interview, "availability-reminder")
        assert not notices(candidate, interview, "availability-reminder")
    action(panel, interview, "slot-response", "available", slot=slot)
    action(hr, interview, "confirm-slot", slot=slot, status=204 if available else 409)
action(panel, interview, "panel-feedback", "recommend", "Attended. Scenario explanation was clear.")
assert len([slot for slot in finish(interview)["slots"] if slot["confirmed"]]) == 1
print("PASS CT1, scheduling retry, advance schedule message and panel feedback")

second = submit(ct1)
action(hr, second, "permission", "permit")
screen(second)
action(hr, second, "propose-slot", notes="Same panel window", at=now(2))
slot = hr.call(f"/applications/{second}")["slots"][0]["id"]
action(candidate, second, "slot-response", "available", slot=slot)
action(panel, second, "slot-response", "available", slot=slot)
action(hr, second, "confirm-slot", slot=slot, status=409)
age_sql(f"UPDATE Cases SET DueAt = DATEADD(hour, -1, SYSDATETIMEOFFSET()) WHERE Id = {second}")
assert any(row["id"] == second for row in hr.call("/applications?stage=Scheduling&overdue=true")["items"])
action(hr, second, "delay-followup", notes="Contacted the panel for an alternative.")
assert hr.call(f"/applications/{second}")["stage"] == "Scheduling"
assert all(row["id"] != second for row in hr.call("/applications?stage=Scheduling&overdue=true")["items"])
print("PASS confirmed slot exclusivity and independent T_monitor follow-up")

declined = submit(ct2)
action(hr, declined, "permission", "permit")
screen(declined)
assert finish(declined, False)["offer"] is None
policy = submit(ct2)
action(hr, policy, "permission", "permit")
action(hr, policy, "completeness", "complete")
action(hr, policy, "eligibility", "ineligible", "Other published requirements unmet.")
action(hr, policy, "policy", "Pending", "Confirm outstanding evidence.", at=now(-1))
assert any(row["id"] == policy for row in hr.call("/applications?stage=PendingReview&overdue=true")["items"])
action(hr, policy, "policy", "Rejected", "Requirements not met after review.")
action(hr, policy, "notify")
action(hr, policy, "close")
denied = submit(ct2)
action(hr, denied, "permission", "deny", "Processing permission denied.")
assert hr.call(f"/applications/{denied}")["stage"] == "Policy"

no_correction = submit(opening(False, False), False)
action(hr, no_correction, "permission", "permit")
action(hr, no_correction, "completeness", "clarify", "Applicant must upload CV.", status=400)
action(hr, no_correction, "completeness", "decline-clarification", "Policy disallows correction.")
assert hr.call(f"/applications/{no_correction}")["stage"] == "Policy"

not_shortlisted = submit(ct2)
action(hr, not_shortlisted, "permission", "permit")
action(hr, not_shortlisted, "completeness", "complete")
action(hr, not_shortlisted, "eligibility", "eligible", "Published requirements met.")
action(hr, not_shortlisted, "screening", notes="Portfolio did not show relevant experience.")
action(manager, not_shortlisted, "shortlist", "decline", "Evidence insufficient.")
assert hr.call(f"/applications/{not_shortlisted}")["stage"] == "Policy"
print("PASS permission, disallowed clarification and non-shortlist policy routing")

aged_review = submit(ct2)
age_sql(f"UPDATE Cases SET ReceivedAt = DATEADD(day, -12, SYSDATETIMEOFFSET()) WHERE Id = {aged_review}")
action(hr, aged_review, "permission", "permit")
query = f"/applications?stage=Completeness&openingId={ct2}&overdue=true"
assert any(row["id"] == aged_review and row["dueAt"] for row in hr.call(query)["items"])
action(hr, aged_review, "completeness", "complete")
assert all(row["id"] != aged_review for row in hr.call(query)["items"])
print("PASS SQL Server combines stage, opportunity and an overdue completeness deadline")

print("PASS persisted objective eligibility checks retain human decisions; assigned reminders reach the correct inbox")

flagged = submit(ct2, degree="Information Systems")
action(hr, flagged, "permission", "permit")
action(hr, flagged, "completeness", "complete")
checks = hr.call(f"/applications/{flagged}")
assert checks["eligibilityCheckedAt"] and not checks["degreeMatches"] and checks["semesterMatches"]
assert candidate.call(f"/applications/{flagged}")["eligibilityCheckedAt"] is None
action(hr, flagged, "eligibility", "eligible", "Verified equivalence.", status=400)
action(hr, flagged, "eligibility", "eligible", "Verified equivalence.", override="Published policy permits documented equivalent degrees.")
assert any("HR override" in (e["notes"] or "") for e in hr.call(f"/applications/{flagged}")["events"])

expires = submit(ct2, False)
action(hr, expires, "permission", "permit")
due = (dt.datetime.now(dt.UTC) + dt.timedelta(hours=1)).isoformat()
action(hr, expires, "completeness", "clarify", "Upload the missing CV.", at=due)
first_reminder = wait_for_notice(candidate, expires, "clarification-reminder")
time.sleep(1.5)
assert len(notices(candidate, expires, "clarification-reminder")) == 1
extension = (dt.datetime.now(dt.UTC) + dt.timedelta(days=1)).isoformat()
action(hr, expires, "extend-clarification", notes="Granted extra time under the published policy.", at=extension)
assert notices(candidate, expires, "clarification-extension")
assert candidate.call(f"/applications/{expires}")["dueAt"] > due[:16]
age_sql(f"UPDATE Cases SET DueAt=DATEADD(minute,-1,SYSDATETIMEOFFSET()) WHERE Id={expires}")
wait_for_notice(hr, expires, "clarification-review")
wait_for_notice(candidate, expires, "clarification-expired")
expired = hr.call(f"/applications/{expires}")
assert expired["stage"] == "Policy" and expired["outcome"] is None and expired["dueAt"] is None
assert any(e["action"] == "clarification-expired" for e in expired["events"])
assert not notices(candidate, expires, "final")
data, headers = multipart({"version": candidate.call(f"/applications/{expires}")["version"],
    "name": "Fictional Candidate", "phone": "03000000000", "degree": "Computer Science",
    "semester": 6, "skills": "Analysis"}, True)
candidate.call(f"/applications/{expires}/correction", data, 403, headers)
action(hr, expires, "policy", "Rejected", "Reviewed and determined outcome under policy.")
action(hr, expires, "notify")
action(hr, expires, "close")
print("PASS clarification deadline, private deduplicated reminder, extension, late correction block, and HR policy closure")

reviewer = Session()
reviewer.call("/auth/login", {"email": "panelreviewer@internship.example", "password": PASSWORD}, status=204)
reviewer.call("/auth/csrf", status=204)
joint = submit(opening(True, second_reviewer=True))
action(hr, joint, "permission", "permit")
screen(joint)
reviewer.call(f"/applications/{joint}", status=404)
action(hr, joint, "propose-slot", notes="Joint observer meeting room", at=now(4))
joint_slot = hr.call(f"/applications/{joint}")["slots"][0]["id"]
action(candidate, joint, "slot-response", "available", slot=joint_slot)
action(panel, joint, "slot-response", "available", slot=joint_slot)
action(hr, joint, "confirm-slot", slot=joint_slot)
assert reviewer.call(f"/applications/{joint}")["panelRatingsPending"] == 2
action(panel, joint, "panel-feedback", "recommend", "Attempt to skip independent ratings.", status=409)
action(panel, joint, "panel-rating", notes="Lead observation.", ratings={"Scenario explanation": 4})
assert not any(event["action"] == "panel-rating" for event in reviewer.call(f"/applications/{joint}")["events"])
action(reviewer, joint, "panel-rating", notes="Second observation.", ratings={"Scenario explanation": 0}, status=400)
action(reviewer, joint, "panel-rating", notes="Second observation.", ratings={"Scenario explanation": 5})
action(reviewer, joint, "panel-rating", notes="Duplicate.", ratings={"Scenario explanation": 5}, status=409)
lead_view = panel.call(f"/applications/{joint}")
assert len([event for event in lead_view["events"] if event["action"] == "panel-rating"]) == 2
assert lead_view["panelRatingsPending"] == 0
action(reviewer, joint, "panel-feedback", "recommend", "Wrong reviewer.", status=403)
action(panel, joint, "panel-feedback", "recommend", "Discussed both independent ratings and agreed.")
assert all(event["action"] != "panel-rating" for event in manager.call(f"/applications/{joint}")["events"])
finish(joint)
print("PASS independent 1–5 panel ratings, private until submitted, followed by lead joint feedback and normal approval closure")

metrics = hr.call("/reports")
match = next(item for item in metrics if item["name"] == "Final outcomes communicated")
assert match["met"] == match["total"] == 6
assert next(item for item in metrics if item["name"] == "Outcome notifications on time")["total"] == 6
print("PASS decline, pending review, outcome deadline and SQL-backed report reconciliation")






