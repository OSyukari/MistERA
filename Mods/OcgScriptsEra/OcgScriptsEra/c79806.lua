-- Lewd Abyss Script - Forced Audition (79806)
local s,id=GetID()
local SET_ERA_ABYSSACTOR=SET_ERA_ABYSSACTOR or 0xe70
function s.initial_effect(c)
	-- ① If you control an EraAbyssActor card: target 1 opp face-up Female monster; take control until End Phase
	local e1=Effect.CreateEffect(c)
	e1:SetDescription(aux.Stringid(id,0))
	e1:SetCategory(CATEGORY_CONTROL)
	e1:SetType(EFFECT_TYPE_ACTIVATE)
	e1:SetProperty(EFFECT_FLAG_CARD_TARGET)
	e1:SetCode(EVENT_FREE_CHAIN)
	e1:SetCountLimit(1,id)
	e1:SetCondition(s.con1)
	e1:SetTarget(s.tg1)
	e1:SetOperation(s.op1)
	c:RegisterEffect(e1)
	-- ② Destroyed by opponent's card effect while an EraAbyssActor card is on either field: SS 1 Female from opp Deck/EX
	local e2=Effect.CreateEffect(c)
	e2:SetDescription(aux.Stringid(id,1))
	e2:SetCategory(CATEGORY_SPECIAL_SUMMON)
	e2:SetType(EFFECT_TYPE_SINGLE+EFFECT_TYPE_TRIGGER_O)
	e2:SetProperty(EFFECT_FLAG_DELAY)
	e2:SetCode(EVENT_DESTROYED)
	e2:SetCountLimit(1,id+100000)
	e2:SetCondition(s.con2)
	e2:SetTarget(s.tg2)
	e2:SetOperation(s.op2)
	c:RegisterEffect(e2)
end
function s.generateFilm(tp,actress)
	if not actress then return end
	if not Duel.IsExistingMatchingCard(function(tc) return tc:IsFaceup() and tc:IsCode(79805) end,tp,LOCATION_FZONE,0,1,nil) then return end
	if Duel.GetLocationCount(1-tp,LOCATION_SZONE)<=0 then return end
	local film=Duel.CreateToken(1-tp,179805)
	if Duel.MoveToField(film,tp,1-tp,LOCATION_SZONE,POS_FACEUP,true) then
		local code=actress:GetCode()
		film:RegisterFlagEffect(179805,RESET_EVENT+RESETS_STANDARD,0,1,code)
		Duel.Hint(HINT_CODE,tp,code)
	end
end
function s.actorfilter(c)
	return c:IsFaceup() and c:IsSetCard(SET_ERA_ABYSSACTOR)
end
function s.con1(e,tp,eg,ep,ev,re,r,rp)
	return Duel.IsExistingMatchingCard(s.actorfilter,tp,LOCATION_ONFIELD,0,1,nil)
end
function s.ctrlfilter(c)
	return c:IsFaceup() and Era.IsFemale(c) and c:IsControlerCanBeChanged()
end
function s.tg1(e,tp,eg,ep,ev,re,r,rp,chk,chkc)
	if chkc then return chkc:IsControler(1-tp) and chkc:IsLocation(LOCATION_MZONE) and s.ctrlfilter(chkc) end
	if chk==0 then return Duel.IsExistingTarget(s.ctrlfilter,tp,0,LOCATION_MZONE,1,nil) end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_CONTROL)
	local g=Duel.SelectTarget(tp,s.ctrlfilter,tp,0,LOCATION_MZONE,1,1,nil)
	Duel.SetOperationInfo(0,CATEGORY_CONTROL,g,1,0,0)
end
function s.op1(e,tp,eg,ep,ev,re,r,rp)
	local tc=Duel.GetFirstTarget()
	if tc and tc:IsRelateToEffect(e) and tc:IsFaceup() and Duel.GetControl(tc,tp,PHASE_END,1) then
		Era.Trigger(e:GetHandler(),"audition",tc,500,tc,tp)
		s.generateFilm(tp,tc)
	end
end
function s.con2(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	return c:IsReason(REASON_EFFECT) and rp==1-tp
		and Duel.IsExistingMatchingCard(s.actorfilter,tp,LOCATION_ONFIELD,LOCATION_ONFIELD,1,nil)
end
function s.spfilter(c,e,tp)
	if not (c:IsType(TYPE_MONSTER) and Era.IsFemale(c)) then return false end
	if not c:IsCanBeSpecialSummoned(e,0,tp,false,false) then return false end
	if c:IsLocation(LOCATION_EXTRA) then
		return Duel.GetLocationCountFromEx(tp,tp,nil,c)>0
	end
	return Duel.GetLocationCount(tp,LOCATION_MZONE)>0
end
function s.tg2(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.IsExistingMatchingCard(s.spfilter,tp,0,LOCATION_DECK+LOCATION_EXTRA,1,nil,e,tp) end
	Duel.SetOperationInfo(0,CATEGORY_SPECIAL_SUMMON,nil,1,1-tp,LOCATION_DECK+LOCATION_EXTRA)
end
function s.op2(e,tp,eg,ep,ev,re,r,rp)
	local g=Duel.GetMatchingGroup(s.spfilter,tp,0,LOCATION_DECK+LOCATION_EXTRA,nil,e,tp)
	if #g==0 then return end
	Duel.ConfirmCards(tp,g)
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_SPSUMMON)
	local tc=g:Select(tp,1,1,nil):GetFirst()
	Duel.ShuffleDeck(1-tp)
	if tc and Duel.SpecialSummon(tc,0,tp,tp,false,false,POS_FACEUP)>0 then
		Era.Trigger(e:GetHandler(),"audition_destroy",tc,500,tc,tp)
		s.generateFilm(tp,tc)
	end
end
