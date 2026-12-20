--99606 性転換砲ダルマ・カルマ (Gender-Swap Cannon Daruma Karma)
local s,id=GetID()
function s.initial_effect(c)
	--① Swap Male <-> Female for all face-up monsters on the field; each player sends all monsters they control whose gender did not change to the GY
	local e1=Effect.CreateEffect(c)
	e1:SetDescription(aux.Stringid(id,0))
	e1:SetCategory(CATEGORY_TOGRAVE)
	e1:SetType(EFFECT_TYPE_ACTIVATE)
	e1:SetCode(EVENT_FREE_CHAIN)
	e1:SetTarget(s.target)
	e1:SetOperation(s.activate)
	c:RegisterEffect(e1)
end

function s.target(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.GetFieldGroupCount(tp,LOCATION_MZONE,LOCATION_MZONE)>0 end
end
function s.activate(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	local g=Duel.GetMatchingGroup(Card.IsFaceup,tp,LOCATION_MZONE,LOCATION_MZONE,nil)
	local unchanged=Group.CreateGroup()
	local swapped=Group.CreateGroup()
	for tc in aux.Next(g) do
		local gd=Era.Gender(tc)
		if gd==ERA_GENDER_FEMALE then
			Era.SetGender(tc,c,ERA_GENDER_MALE,RESET_EVENT+RESETS_STANDARD)
			swapped:AddCard(tc)
		elseif gd==ERA_GENDER_MALE then
			Era.SetGender(tc,c,ERA_GENDER_FEMALE,RESET_EVENT+RESETS_STANDARD)
			swapped:AddCard(tc)
		else
			unchanged:AddCard(tc)
		end
	end
	--Face-down monsters also did not change gender
	local fd=Duel.GetMatchingGroup(Card.IsFacedown,tp,LOCATION_MZONE,LOCATION_MZONE,nil)
	unchanged:Merge(fd)
	if #unchanged>0 then
		Duel.SendtoGrave(unchanged,REASON_RULE)
	end
	Era.Trigger(c,"karma",swapped,0,c)
end
