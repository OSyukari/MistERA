--79746 嫔镇龙穴格局 (Pinzhen Dragon-Lair Formation)
local s,id=GetID()
function s.initial_effect(c)
	--① Activate (1/turn): each player may send 1 "Pinzhen" monster or non-Zombie Female from Deck to GY (no triggers) + Zombie EX lock
	local e1=Effect.CreateEffect(c)
	e1:SetDescription(aux.Stringid(id,0))
	e1:SetCategory(CATEGORY_TOGRAVE)
	e1:SetType(EFFECT_TYPE_ACTIVATE)
	e1:SetCode(EVENT_FREE_CHAIN)
	e1:SetCountLimit(1,id+EFFECT_COUNT_CODE_OATH)
	e1:SetOperation(s.activate)
	c:RegisterEffect(e1)
	--② HOPT Main Phase: destroy 1 other own card -> Set 1 other "Pinzhen" S/T from Deck/GY, then opt flip face-down 99635 face-up
	local e2=Effect.CreateEffect(c)
	e2:SetDescription(aux.Stringid(id,1))
	e2:SetCategory(CATEGORY_DESTROY)
	e2:SetType(EFFECT_TYPE_IGNITION)
	e2:SetProperty(EFFECT_FLAG_CARD_TARGET)
	e2:SetRange(LOCATION_FZONE)
	e2:SetCountLimit(1,id+100000)
	e2:SetTarget(s.settg)
	e2:SetOperation(s.setop)
	c:RegisterEffect(e2)
	--③ Each End Phase: all your Female "Pinzhen" Xyz Monsters gain +1 Xyz material
	local e3=Effect.CreateEffect(c)
	e3:SetDescription(aux.Stringid(id,2))
	e3:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_TRIGGER_O)
	e3:SetCode(EVENT_PHASE+PHASE_END)
	e3:SetRange(LOCATION_FZONE)
	e3:SetCountLimit(1)
	e3:SetCondition(s.epcon)
	e3:SetOperation(s.epop)
	c:RegisterEffect(e3)
end

function s.sendfilter(c)
	return c:IsType(TYPE_MONSTER) and c:IsAbleToGrave()
		and (c:IsSetCard(SET_PINZHEN) or Era.PinzhenIsNonZombieFemale(c))
end
function s.activate(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	for _,p in ipairs({tp,1-tp}) do
		if Duel.IsExistingMatchingCard(s.sendfilter,p,LOCATION_DECK,0,1,nil)
			and Duel.SelectYesNo(p,aux.Stringid(id,3)) then
			Duel.Hint(HINT_SELECTMSG,p,HINTMSG_TOGRAVE)
			local tc=Duel.SelectMatchingCard(p,s.sendfilter,p,LOCATION_DECK,0,1,1,nil):GetFirst()
			if tc then Era.PinzhenSendNoTrigger(tc,c) end
		end
	end
	Era.PinzhenLockZombieEx(c,tp)
end

function s.setfilter(c)
	return c:IsSetCard(SET_PINZHEN) and c:IsType(TYPE_SPELL+TYPE_TRAP) and not c:IsCode(id) and c:IsSSetable()
end
function s.desfilter(c,tp)
	if Duel.GetLocationCount(tp,LOCATION_SZONE)>0 then return true end
	return c:IsLocation(LOCATION_SZONE) and c:GetSequence()<5
end
function s.settg(e,tp,eg,ep,ev,re,r,rp,chk,chkc)
	local c=e:GetHandler()
	if chkc then return chkc:IsOnField() and chkc:IsControler(tp) and chkc~=c and s.desfilter(chkc,tp) end
	if chk==0 then return Duel.IsExistingTarget(s.desfilter,tp,LOCATION_ONFIELD,0,1,c,tp)
		and Duel.IsExistingMatchingCard(s.setfilter,tp,LOCATION_DECK+LOCATION_GRAVE,0,1,nil) end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_DESTROY)
	local g=Duel.SelectTarget(tp,s.desfilter,tp,LOCATION_ONFIELD,0,1,1,c,tp)
	Duel.SetOperationInfo(0,CATEGORY_DESTROY,g,1,0,0)
end
function s.flipfilter(c)
	return c:IsFacedown() and c:IsCode(99635)
end
function s.setop(e,tp,eg,ep,ev,re,r,rp)
	local tc=Duel.GetFirstTarget()
	if not (tc and tc:IsRelateToEffect(e)) then return end
	if Duel.Destroy(tc,REASON_EFFECT)==0 then return end
	if Duel.GetLocationCount(tp,LOCATION_SZONE)<=0 then return end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_SET)
	local sc=Duel.SelectMatchingCard(tp,aux.NecroValleyFilter(s.setfilter),tp,LOCATION_DECK+LOCATION_GRAVE,0,1,1,nil):GetFirst()
	if sc and Duel.SSet(tp,sc)>0 then
		if Duel.IsExistingMatchingCard(s.flipfilter,tp,LOCATION_SZONE,0,1,nil)
			and Duel.SelectYesNo(tp,aux.Stringid(id,4)) then
			Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_FACEUP)
			local pot=Duel.SelectMatchingCard(tp,s.flipfilter,tp,LOCATION_SZONE,0,1,1,nil):GetFirst()
			if pot then
				Duel.ChangePosition(pot,POS_FACEUP)
			end
		end
	end
end

function s.xyzfilter(c)
	return c:IsFaceup() and c:IsSetCard(SET_PINZHEN) and c:IsType(TYPE_XYZ) and Era.IsFemale(c)
end
function s.epcon(e,tp,eg,ep,ev,re,r,rp)
	return Duel.IsExistingMatchingCard(s.xyzfilter,tp,LOCATION_MZONE,0,1,nil)
end
function s.epop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	local g=Duel.GetMatchingGroup(s.xyzfilter,tp,LOCATION_MZONE,0,nil)
	if #g==0 then return end
	for tc in aux.Next(g) do
		Era.AddXyzMaterial(tc,tp,1)
	end
	Era.Trigger(c,"turnend",g,#g,c)
end
