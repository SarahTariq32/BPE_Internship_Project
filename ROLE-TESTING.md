# Test the Internship Portal by role

Open [the local portal](https://localhost:7443). Use the shared demo password in your Windows temporary folder under BPE-Internship-Portal, in Demo sign-in.txt. The table lists the accounts already created, so you can sign in directly.

| Role | Email |
|---|---|
| Applicant | candidate@internship.example |
| HR / Recruitment | hr@internship.example |
| Hiring Manager | hiringmanager@internship.example |
| Evaluation Panel | evaluationpanel@internship.example |
| Approving Authority | approvingauthority@internship.example |

Use the same reference each time you switch roles. To keep the number of sign-ins down, finish the same stage for both cases whenever possible. Start with the **Applicant**, then switch to **HR**, then **Hiring Manager**. After shortlisting, the routes branch and later meet at **Recommendation**.

| Opening | Route |
|---|---|
| Operations Documentation Intern | CT2. Goes from shortlist directly to recommendation. |
| Business Process Analyst Intern | CT1. Requires scheduling and panel assessment before recommendation. |

## Applicant

1. Open **Openings**, select **View requirements** and check the criteria, CV requirement, deadline and assessment requirement. Submit both openings. Use the name **Ayesha Demo**, phone **03000000000**, degree **Computer Science**, semester **6**, and skills **Mapped a process and documented its handoffs**. Attach a non-sensitive sample PDF as **CV**, at most 5 MiB. Each submission must show a different application reference and the **Permission** stage. Find both in **My applications**.
2. Return after HR requests CT1 availability. Open the CT1 case and select **Respond to a slot**, choose the proposed time, select **Available**, and save. Verify that the slot records the applicant response and that **Scheduling** continues until HR confirms. Once confirmed, check **Inbox** for the date, time and place or link.
3. Return after HR sends the outcomes. For each selected case, verify exactly one **Final** inbox message, the correct case reference, and the **Closed** stage after HR closes it. Open **Internship offer** and try **Print offer**. Mark the inbox message as read and reopen the inbox to check that the read status persists.
4. Test clarification on a new case. Submit without a CV, wait for HR to choose **Clarify**, open the correction form, upload a CV and save. Verify the same reference returns to **Completeness** and the history records the correction. Staff screening notes and authority decision reasons should stay out of the applicant view.

## HR / Recruitment

1. Check **Manage openings**. The two demo openings are already published. To test publication, have the Hiring Manager save a fresh draft named **Publication test**. Verify that it appears as **Draft** in HR and stays out of public **Openings**. Select **Publish**, then verify it appears in public **Openings** with the manager's criteria. The publish action should disappear.
2. Go to **Work queue**. Select **Permission** and **Operations Documentation Intern**. The CT2 case should match. Change the opening to **Business Process Analyst Intern**. The CT1 case should match instead. Selections apply immediately. With a fresh case, checking **Due or overdue** should hide it until its deadline passes. Uncheck the box or use **Clear filters** to restore the queue.
3. Open both references. Save **Check processing permission → Permit**, **Record completeness → Complete**, then **Record eligibility → Eligible**. Use **Degree and semester meet the requirements** as the eligibility reason. In **Submit screening scorecard**, enter a finding for each published criterion, such as **Relevant workflow coursework**, and an overall note, such as **Clear, relevant evidence**. Each case should finish at **Shortlist**. HR's screen supplies findings to the manager.
4. After the manager shortlists CT1, select **Propose a 30-minute slot**. Use a future date at **10:00 AM PKT** and enter **Meeting Room 2. Bring a short workflow example.** Verify that the case stays at **Scheduling** until the applicant and panel both select **Available**. Then use **Confirm and send schedule**. Check that the slot is confirmed and the case is now **Assessment**. If a party selects **Unavailable**, propose another slot. An overdue scheduling follow-up records an HR action and leaves the case in **Scheduling**.
5. Once the authority approves, use **Prepare offer** and enter **Dear Ayesha Demo, we are pleased to offer you this internship. Please contact HR to confirm your start date.** Save **Send final outcome**, then save **Close application**. Expected stages are **Offer → Outcome → Close → Closed**. For a declined recommendation, confirm the case goes directly to **Outcome** and no offer action appears. Closure should become available only after sending the outcome.
6. Test an exception on a fresh case. For a missing CV, choose **Record completeness → Clarify** and enter **Please upload your CV**. Recheck when the correction comes back. For a policy case, deny processing with a reason, or record ineligibility with an unmet criterion. HR should see **Policy**. Choose **Pending**, give the reason and set a review date that has already passed for the demo. Filter **Pending Review** and **Due or overdue**. Reopen the record, enter the final policy outcome and reason, notify, then close.

## Hiring Manager

1. Go to **Manage openings**. To test the F1 handoff, define **Publication test**, a short description, **Computer Science**, minimum semester **4**, **CV**, a future deadline and the demo approving authority. Add screening criteria, for example **Relevant coursework** and **Evidence quality** on separate lines. If testing CT1, check **Interview or assessment required**, enter assessment criteria and select the demo panel representative. Save the draft and verify it says **Draft**. Switch to HR to publish it.
2. Open both submitted cases at **Shortlist**. Review HR's findings. Choose **Decide shortlist → Shortlist** and use **The published criteria are met**. After saving, verify CT2 is **Recommendation** and CT1 is **Scheduling**.
3. On CT2 immediately, and on CT1 after the panel completes its feedback, select **Submit hiring recommendation → Recommend** and enter **Evidence supports selection for this opening**. Both should reach **Approval**. On CT1, verify the history contains separate panel feedback before your hiring recommendation.
4. On an extra case, choose **Decline** under **Decide shortlist** and enter a reason. Verify it goes to HR's **Policy** stage.

## Evaluation Panel

1. Open the assigned CT1 case when it is **Scheduling**. Select **Respond to a slot**, choose the proposed time, and select **Available**. Confirm your response is visible.
2. After HR confirms, open the same case at **Assessment**. Verify the date and location. For demo purposes, simulate a completed interview. In **Submit panel feedback**, choose **Recommend**, enter **Clearly explained intake, review and approval** for **Explain a workflow**, **Suggested a document checklist** for **Identify an improvement**, and **Attended and answered both questions** for the overall feedback. The panel returns to its queue and the manager should see the case at **Recommendation**.
3. Verify CT2 needs no panel feedback and appears in no assessment queue.

## Approving Authority

1. Open **Work queue** and select the assigned **Approval** case. Review the manager's recommendation and, for CT1, the panel feedback. Select **Record final authority decision → Approve** and enter **Reviewed the evidence and approved the recommendation**. The next stage is **Offer**.
2. On a separate case, choose **Decline** and enter **The evidence did not justify approval**. Verify the stage is **Outcome**. As HR, verify there is no offer action, then send the outcome and close the case.
3. Verify that the approval action is absent for HR and that the Hiring Manager's shortlist or recommendation alone never unlocks an offer.

The opening split comes from Deliverable 2, sections 2.1 and 2.2, and the Case/Function Matrix. **F1** gives role definition, criteria, documents and deadline to the Hiring Manager. **F2** gives announcement and publication to HR. Testing the manager draft and HR publication with two accounts verifies that handoff.
