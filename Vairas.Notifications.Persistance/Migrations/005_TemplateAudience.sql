-- AC-027: a school may word a notification differently for learners and for instructors. 'All' is the text used when
-- no text exists for the recipient's own audience.
ALTER TABLE notification_template ADD COLUMN audience varchar(12) NOT NULL DEFAULT 'All';
ALTER TABLE notification_template ADD CONSTRAINT nt_audience CHECK (audience IN ('All','Student','Teacher'));
DROP INDEX nt_one_active;
CREATE UNIQUE INDEX nt_one_active ON notification_template(school_id, notification_type, audience)
WHERE status = 'Active';
