--サキューベ・ヴァルモニカ / Succube Vaalmonica
local s,id,o=GetID()
function s.initial_effect(c)
	Era.EnablePendulumAttribute(c)
	c:EnableCounterPermit(0x6a,LOCATION_SZONE)
	--P1: place Resonance Counter on LP change
	local e1=Effect.CreateEffect(c)
	e1:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_CONTINUOUS)
	e1:SetCode(EVENT_RECOVER)
	e1:SetRange(LOCATION_SZONE)
	e1:SetCondition(s.ctcon)
	e1:SetOperation(s.ctop)
	c:RegisterEffect(e1)
	local e1b=e1:Clone()
	e1b:SetCode(EVENT_DAMAGE)
	c:RegisterEffect(e1b)
	--P2: End Phase SS self if 3+ Resonance Counters
	local e2=Effect.CreateEffect(c)
	e2:SetDescription(aux.Stringid(id,0))
	e2:SetCategory(CATEGORY_SPECIAL_SUMMON)
	e2:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_TRIGGER_O)
	e2:SetCode(EVENT_PHASE+PHASE_END)
	e2:SetRange(LOCATION_SZONE)
	e2:SetCountLimit(1,id)
	e2:SetCondition(s.spcon)
	e2:SetTarget(s.sptg)
	e2:SetOperation(s.spop)
	c:RegisterEffect(e2)
	--P3: OPT SS Selettrice Vaalmonica from hand/Deck/GY
	local e3=Effect.CreateEffect(c)
	e3:SetDescription(aux.Stringid(id,1))
	e3:SetCategory(CATEGORY_SPECIAL_SUMMON)
	e3:SetType(EFFECT_TYPE_IGNITION)
	e3:SetRange(LOCATION_SZONE)
	e3:SetCountLimit(1)
	e3:SetCondition(function(e) return e:GetHandler():IsFaceup() end)
	e3:SetTarget(s.seltg)
	e3:SetOperation(s.selop)
	c:RegisterEffect(e3)
	--Hidden P continuous: own Selettrice becomes aroused & touchable
	local e4=Effect.CreateEffect(c)
	e4:SetType(EFFECT_TYPE_FIELD)
	e4:SetCode(EFFECT_ERA_AROUSED)
	e4:SetRange(LOCATION_SZONE)
	e4:SetTargetRange(LOCATION_MZONE,0)
	e4:SetCondition(function(e) return e:GetHandler():IsFaceup() end)
	e4:SetTarget(aux.TargetBoolFunction(Card.IsCode,23093373))
	c:RegisterEffect(e4)
	local e4b=e4:Clone()
	e4b:SetCode(EFFECT_ERA_TOUCH)
	c:RegisterEffect(e4b)
	--M1: On SS while controlling Selettrice: burn per Dimonno, heal per Angello, optional Vaalmonica Synchro
	local e5=Effect.CreateEffect(c)
	e5:SetDescription(aux.Stringid(id,2))
	e5:SetCategory(CATEGORY_DAMAGE+CATEGORY_RECOVER+CATEGORY_SPECIAL_SUMMON)
	e5:SetType(EFFECT_TYPE_SINGLE+EFFECT_TYPE_TRIGGER_O)
	e5:SetProperty(EFFECT_FLAG_DELAY)
	e5:SetCode(EVENT_SPSUMMON_SUCCESS)
	e5:SetCondition(s.lpcon)
	e5:SetTarget(s.lptg)
	e5:SetOperation(s.lpop)
	c:RegisterEffect(e5)
	--M2: Send 79628 or 99640 from Deck to GY and apply its activation effect
	local e6=Effect.CreateEffect(c)
	e6:SetDescription(aux.Stringid(id,3))
	e6:SetCategory(CATEGORY_TOGRAVE)
	e6:SetType(EFFECT_TYPE_IGNITION)
	e6:SetRange(LOCATION_MZONE)
	e6:SetCountLimit(1,id+100)
	e6:SetTarget(s.cptg)
	e6:SetOperation(s.cpop)
	c:RegisterEffect(e6)
end
s.mentioned_counter={
	[0x6a]=true,
}
function s.ctcon(e,tp,eg,ep,ev,re,r,rp)
	return e:GetHandler():IsFaceup() and ep==tp and ev>0
end
function s.ctop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	c:AddCounter(0x6a,1)
	if c:GetCounter(0x6a)==3 then
		Duel.RaiseEvent(c,EVENT_CUSTOM+39210885,e,0,tp,tp,0)
	end
end
function s.spcon(e,tp,eg,ep,ev,re,r,rp)
	return e:GetHandler():IsFaceup() and e:GetHandler():GetCounter(0x6a)>=3
end
function s.sptg(e,tp,eg,ep,ev,re,r,rp,chk)
	local c=e:GetHandler()
	if chk==0 then return Duel.GetLocationCount(tp,LOCATION_MZONE)>0
		and c:IsCanBeSpecialSummoned(e,0,tp,false,false) end
	Duel.SetOperationInfo(0,CATEGORY_SPECIAL_SUMMON,c,1,0,0)
end
function s.spop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	if c:IsRelateToEffect(e) then
		Duel.SpecialSummon(c,0,tp,tp,false,false,POS_FACEUP)
	end
end
function s.selfilter(c,e,tp)
	return c:IsCode(23093373) and c:IsCanBeSpecialSummoned(e,0,tp,false,false)
end
function s.seltg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.GetLocationCount(tp,LOCATION_MZONE)>0
		and Duel.IsExistingMatchingCard(s.selfilter,tp,LOCATION_HAND+LOCATION_DECK+LOCATION_GRAVE,0,1,nil,e,tp) end
	Duel.SetOperationInfo(0,CATEGORY_SPECIAL_SUMMON,nil,1,tp,LOCATION_HAND+LOCATION_DECK+LOCATION_GRAVE)
end
function s.selop(e,tp,eg,ep,ev,re,r,rp)
	if Duel.GetLocationCount(tp,LOCATION_MZONE)<=0 then return end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_SPSUMMON)
	local g=Duel.SelectMatchingCard(tp,aux.NecroValleyFilter(s.selfilter),tp,LOCATION_HAND+LOCATION_DECK+LOCATION_GRAVE,0,1,1,nil,e,tp)
	if #g>0 then
		Duel.SpecialSummon(g,0,tp,tp,false,false,POS_FACEUP)
	end
end
function s.lpcon(e,tp,eg,ep,ev,re,r,rp)
	return Duel.IsExistingMatchingCard(aux.AND(Card.IsFaceup,Card.IsCode),tp,LOCATION_MZONE,0,1,nil,23093373)
end
function s.cntfilter(c,code)
	return c:IsCode(code) and (not c:IsLocation(LOCATION_ONFIELD+LOCATION_EXTRA) or c:IsFaceup())
end
function s.lptg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return true end
end
function s.synmatfilter(c)
	return c:IsFaceup() and c:IsSetCard(SET_VAALMONICA)
end
function s.lpop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	local dg=Duel.GetMatchingGroup(s.cntfilter,tp,LOCATION_ONFIELD+LOCATION_EXTRA+LOCATION_GRAVE,0,nil,30432463)
	local dcnt=#dg
	if dcnt>0 then
		Era.Trigger(c,"ss_dimonno",dg:GetFirst(),dcnt,nil,tp)
		for i=1,dcnt do
			Duel.Damage(tp,500,REASON_EFFECT)
		end
	end
	local ag=Duel.GetMatchingGroup(s.cntfilter,tp,LOCATION_ONFIELD+LOCATION_EXTRA+LOCATION_GRAVE,0,nil,3048768)
	local acnt=#ag
	if acnt>0 then
		Era.Trigger(c,"ss_angello",ag:GetFirst(),acnt,nil,tp)
		for i=1,acnt do
			Duel.Recover(tp,500,REASON_EFFECT)
		end
	end
	local mg=Duel.GetMatchingGroup(s.synmatfilter,tp,LOCATION_MZONE,0,nil)
	local sg=Duel.GetMatchingGroup(Card.IsSynchroSummonable,tp,LOCATION_EXTRA,0,nil,nil,mg)
	if #sg>0 and Duel.SelectYesNo(tp,aux.Stringid(id,4)) then
		Duel.BreakEffect()
		Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_SPSUMMON)
		local sc=sg:Select(tp,1,1,nil):GetFirst()
		if sc then
			Duel.SynchroSummon(tp,sc,nil,mg)
		end
	end
end
function s.cpfilter(c)
	return c:IsCode(79628,99640) and c:IsAbleToGrave()
end
function s.cptg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.IsExistingMatchingCard(s.cpfilter,tp,LOCATION_DECK,0,1,nil) end
	Duel.SetOperationInfo(0,CATEGORY_TOGRAVE,nil,1,tp,LOCATION_DECK)
end
function s.cpop(e,tp,eg,ep,ev,re,r,rp)
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_TOGRAVE)
	local tc=Duel.SelectMatchingCard(tp,s.cpfilter,tp,LOCATION_DECK,0,1,1,nil):GetFirst()
	if not tc or Duel.SendtoGrave(tc,REASON_EFFECT)==0 or not tc:IsLocation(LOCATION_GRAVE) then return end
	local te=tc:GetActivateEffect()
	if te then
		local op=te:GetOperation()
		if op then op(e,tp,eg,ep,ev,re,r,rp) end
	end
end
