--ゴブリン奇襲部隊 (Goblin Ambush Squad)
function c39650.initial_effect(c)
	--① Quick: if opponent controls a female monster, Special Summon from hand (once per Chain)
	local e1=Effect.CreateEffect(c)
	e1:SetCategory(CATEGORY_SPECIAL_SUMMON)
	e1:SetType(EFFECT_TYPE_QUICK_O)
	e1:SetCode(EVENT_FREE_CHAIN)
	e1:SetRange(LOCATION_HAND)
	e1:SetCountLimit(1,EFFECT_COUNT_CODE_CHAIN)
	e1:SetCondition(c39650.spcon)
	e1:SetTarget(c39650.sptg)
	e1:SetOperation(c39650.spop)
	c:RegisterEffect(e1)
	--② Sent from field to GY (Tributed / destroyed): SS 1 other Goblin from hand/Deck, then weaken 1 opp female
	local e2=Effect.CreateEffect(c)
	e2:SetCategory(CATEGORY_SPECIAL_SUMMON+CATEGORY_ATKCHANGE+CATEGORY_DEFCHANGE)
	e2:SetType(EFFECT_TYPE_SINGLE+EFFECT_TYPE_TRIGGER_O)
	e2:SetProperty(EFFECT_FLAG_DELAY)
	e2:SetCode(EVENT_TO_GRAVE)
	e2:SetCondition(c39650.gycon)
	e2:SetTarget(c39650.gytg)
	e2:SetOperation(c39650.gyop)
	c:RegisterEffect(e2)
	--③ Opponent's monster destroyed by battle and sent to GY: SS this card from GY in Attack Position
	local e3=Effect.CreateEffect(c)
	e3:SetCategory(CATEGORY_SPECIAL_SUMMON)
	e3:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_TRIGGER_O)
	e3:SetProperty(EFFECT_FLAG_DELAY)
	e3:SetCode(EVENT_BATTLE_DESTROYED)
	e3:SetRange(LOCATION_GRAVE)
	e3:SetCondition(c39650.regcon)
	e3:SetTarget(c39650.regtg)
	e3:SetOperation(c39650.regop)
	c:RegisterEffect(e3)
end
function c39650.spcon(e,tp,eg,ep,ev,re,r,rp)
	return Duel.IsExistingMatchingCard(Era.FemaleFilter,tp,0,LOCATION_MZONE,1,nil)
end
function c39650.sptg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.GetLocationCount(tp,LOCATION_MZONE)>0
		and e:GetHandler():IsCanBeSpecialSummoned(e,0,tp,false,false) end
	Duel.SetOperationInfo(0,CATEGORY_SPECIAL_SUMMON,e:GetHandler(),1,0,0)
end
function c39650.spop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	if c:IsRelateToEffect(e) then
		Duel.SpecialSummon(c,0,tp,tp,false,false,POS_FACEUP)
	end
end
function c39650.gycon(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	return c:IsPreviousLocation(LOCATION_ONFIELD) and c:IsReason(REASON_RELEASE+REASON_DESTROY)
end
function c39650.gobfilter(c,e,tp)
	return Era.IsGoblin(c) and not c:IsCode(39650) and c:IsCanBeSpecialSummoned(e,0,tp,false,false)
end
function c39650.gytg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.GetLocationCount(tp,LOCATION_MZONE)>0
		and Duel.IsExistingMatchingCard(c39650.gobfilter,tp,LOCATION_HAND+LOCATION_DECK,0,1,nil,e,tp) end
	Duel.SetOperationInfo(0,CATEGORY_SPECIAL_SUMMON,nil,1,tp,LOCATION_HAND+LOCATION_DECK)
end
function c39650.gyop(e,tp,eg,ep,ev,re,r,rp)
	if Duel.GetLocationCount(tp,LOCATION_MZONE)<=0 then return end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_SPSUMMON)
	local g=Duel.SelectMatchingCard(tp,c39650.gobfilter,tp,LOCATION_HAND+LOCATION_DECK,0,1,1,nil,e,tp)
	if #g>0 and Duel.SpecialSummon(g,0,tp,tp,false,false,POS_FACEUP)>0 then
		local fg=Duel.GetMatchingGroup(Era.FemaleFilter,tp,0,LOCATION_MZONE,nil)
		if #fg>0 then
			Duel.BreakEffect()
			Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_FACEUP)
			local tc=fg:Select(tp,1,1,nil):GetFirst()
			if tc then
				local e1=Effect.CreateEffect(e:GetHandler())
				e1:SetType(EFFECT_TYPE_SINGLE)
				e1:SetCode(EFFECT_UPDATE_ATTACK)
				e1:SetValue(-1000)
				e1:SetReset(RESET_EVENT+RESETS_STANDARD)
				tc:RegisterEffect(e1)
				local e2=e1:Clone()
				e2:SetCode(EFFECT_UPDATE_DEFENSE)
				tc:RegisterEffect(e2)
				Era.Trigger(e:GetHandler(),"weaken",tc)
			end
		end
	end
end
function c39650.regfilter(c,tp)
	return c:IsPreviousControler(1-tp) and c:IsLocation(LOCATION_GRAVE)
end
function c39650.regcon(e,tp,eg,ep,ev,re,r,rp)
	return eg:IsExists(c39650.regfilter,1,nil,tp)
end
function c39650.regtg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.GetLocationCount(tp,LOCATION_MZONE)>0
		and e:GetHandler():IsCanBeSpecialSummoned(e,0,tp,false,false,POS_FACEUP_ATTACK) end
	Duel.SetOperationInfo(0,CATEGORY_SPECIAL_SUMMON,e:GetHandler(),1,0,0)
end
function c39650.regop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	if c:IsRelateToEffect(e) and Duel.SpecialSummon(c,0,tp,tp,false,false,POS_FACEUP_ATTACK)>0 then
		local bg=eg:Filter(c39650.regfilter,nil,tp)
		local gobCount=Duel.GetMatchingGroupCount(Era.IsGoblin,tp,LOCATION_MZONE,0,nil)
		for tc in aux.Next(bg) do
			if Era.IsFemale(tc) then
				Era.Trigger(c,"regroup",tc,gobCount)
			end
		end
	end
end
