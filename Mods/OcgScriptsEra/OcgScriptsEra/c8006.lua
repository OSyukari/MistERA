--グレイラブドル・リクィア (Gray Love Doll Liquia)
local s,id=GetID()
function s.initial_effect(c)
	--Can be treated as a non-Tuner for a Synchro Summon
	local nt=Effect.CreateEffect(c)
	nt:SetType(EFFECT_TYPE_SINGLE)
	nt:SetCode(EFFECT_NONTUNER)
	c:RegisterEffect(nt)
	--① Main Phase (Quick): reveal in hand, send self + 1 hand card to GY, destroy 1 Graydle monster, optional Duelist gen & SS Female to opp
	local e1=Effect.CreateEffect(c)
	e1:SetDescription(aux.Stringid(id,0))
	e1:SetCategory(CATEGORY_TOGRAVE+CATEGORY_DESTROY+CATEGORY_SPECIAL_SUMMON)
	e1:SetType(EFFECT_TYPE_QUICK_O)
	e1:SetCode(EVENT_FREE_CHAIN)
	e1:SetRange(LOCATION_HAND)
	e1:SetHintTiming(0,TIMING_MAIN_END)
	e1:SetCountLimit(1,id)
	e1:SetCondition(function() return Duel.IsMainPhase() end)
	e1:SetCost(s.e1cost)
	e1:SetTarget(s.e1tg)
	e1:SetOperation(s.e1op)
	c:RegisterEffect(e1)
	--② On Normal/Special Summon: change Level to 1..12
	local e2=Effect.CreateEffect(c)
	e2:SetDescription(aux.Stringid(id,3))
	e2:SetType(EFFECT_TYPE_SINGLE+EFFECT_TYPE_TRIGGER_O)
	e2:SetProperty(EFFECT_FLAG_DELAY)
	e2:SetCode(EVENT_SUMMON_SUCCESS)
	e2:SetCountLimit(1,id+100000)
	e2:SetOperation(s.lvop)
	c:RegisterEffect(e2)
	local e2b=e2:Clone()
	e2b:SetCode(EVENT_SPSUMMON_SUCCESS)
	c:RegisterEffect(e2b)
	--③ Once per turn, opponent's Main Phase (Quick): Synchro Summon
	local e3=Effect.CreateEffect(c)
	e3:SetDescription(aux.Stringid(id,4))
	e3:SetCategory(CATEGORY_SPECIAL_SUMMON)
	e3:SetType(EFFECT_TYPE_QUICK_O)
	e3:SetCode(EVENT_FREE_CHAIN)
	e3:SetRange(LOCATION_MZONE)
	e3:SetHintTiming(0,TIMING_MAIN_END)
	e3:SetCountLimit(1)
	e3:SetCondition(function(e,tp) return Duel.GetTurnPlayer()~=tp and Duel.IsMainPhase() end)
	e3:SetTarget(s.sctg)
	e3:SetOperation(s.scop)
	c:RegisterEffect(e3)
end
function s.desfilter(c)
	return c:IsSetCard(SET_GRAYDLE) and c:IsType(TYPE_MONSTER) and not c:IsCode(id)
end
function s.e1cost(e,tp,eg,ep,ev,re,r,rp,chk)
	local c=e:GetHandler()
	if chk==0 then return not c:IsPublic() end
	Duel.ConfirmCards(1-tp,c)
end
function s.e1tg(e,tp,eg,ep,ev,re,r,rp,chk)
	local c=e:GetHandler()
	if chk==0 then
		if not c:IsAbleToGrave() then return false end
		return Duel.IsExistingMatchingCard(function(hc)
			return hc:IsAbleToGrave()
				and Duel.IsExistingMatchingCard(s.desfilter,tp,LOCATION_HAND+LOCATION_DECK+LOCATION_ONFIELD,0,1,Group.FromCards(c,hc))
		end,tp,LOCATION_HAND,0,1,c)
	end
	Duel.SetOperationInfo(0,CATEGORY_TOGRAVE,c,2,tp,LOCATION_HAND)
	Duel.SetOperationInfo(0,CATEGORY_DESTROY,nil,1,tp,LOCATION_HAND+LOCATION_DECK+LOCATION_ONFIELD)
end
function s.is_female_owner(tp)
	local dcode=Era.DuelistCode(tp)
	if dcode<=0 then return false end
	local g=EraGenderTable and EraGenderTable[dcode]
	return g==ERA_GENDER_FEMALE or g==ERA_GENDER_FUTANARI
end
function s.spfilter(c,e,tp)
	return not c:IsSetCard(SET_GRAYDLE) and Era.IsFemale(c)
		and c:IsCanBeSpecialSummoned(e,0,tp,false,false,POS_FACEUP,1-tp)
end
function s.negate_name_turn(c,tp,code)
	local e1=Effect.CreateEffect(c)
	e1:SetType(EFFECT_TYPE_FIELD)
	e1:SetCode(EFFECT_DISABLE)
	e1:SetTargetRange(LOCATION_MZONE,LOCATION_MZONE)
	e1:SetTarget(function(_,tc) return tc:IsCode(code) end)
	e1:SetReset(RESET_PHASE+PHASE_END)
	Duel.RegisterEffect(e1,tp)
	local e2=Effect.CreateEffect(c)
	e2:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_CONTINUOUS)
	e2:SetCode(EVENT_CHAIN_SOLVING)
	e2:SetCondition(function(_,_,_,_,_,re) return re:IsActiveType(TYPE_MONSTER) and re:GetHandler():IsCode(code) end)
	e2:SetOperation(function(_,_,_,_,ev) Duel.NegateEffect(ev) end)
	e2:SetReset(RESET_PHASE+PHASE_END)
	Duel.RegisterEffect(e2,tp)
end
function s.e1op(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	if not c:IsRelateToEffect(e) then return end
	local hg=Duel.GetMatchingGroup(Card.IsAbleToGrave,tp,LOCATION_HAND,0,c)
	if #hg==0 then return end
	local pref=hg:Filter(function(hc)
		return Duel.IsExistingMatchingCard(s.desfilter,tp,LOCATION_HAND+LOCATION_DECK+LOCATION_ONFIELD,0,1,Group.FromCards(c,hc))
	end,nil)
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_TOGRAVE)
	local hc=(#pref>0 and pref or hg):Select(tp,1,1,nil):GetFirst()
	if not hc then return end
	local sg=Group.FromCards(c,hc)
	if Duel.SendtoGrave(sg,REASON_EFFECT)<2 or not sg:IsExists(Card.IsLocation,2,nil,LOCATION_GRAVE) then return end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_DESTROY)
	local dg=Duel.SelectMatchingCard(tp,s.desfilter,tp,LOCATION_HAND+LOCATION_DECK+LOCATION_ONFIELD,0,1,1,nil)
	if #dg==0 or Duel.Destroy(dg,REASON_EFFECT)==0 then return end
	--JP 8006 L158-188: optional Duelist (9990) generation in hand for female duelist
	local all_zones=LOCATION_DECK+LOCATION_HAND+LOCATION_ONFIELD+LOCATION_GRAVE+LOCATION_REMOVED
	if s.is_female_owner(tp)
		and not Duel.IsExistingMatchingCard(Card.IsCode,tp,all_zones,0,1,nil,9990)
		and Duel.SelectYesNo(tp,aux.Stringid(id,1)) then
		local tk=Duel.CreateToken(tp,9990)
		Duel.SendtoHand(tk,tp,REASON_EFFECT)
		Era.Trigger(c,"gen_master",nil,0,nil,tp)
	end
	--Optional SS of 1 non-Graydle Female monster to opponent's field
	if Duel.GetLocationCount(1-tp,LOCATION_MZONE)>0
		and Duel.IsExistingMatchingCard(aux.NecroValleyFilter(s.spfilter),tp,LOCATION_HAND+LOCATION_DECK+LOCATION_GRAVE,0,1,nil,e,tp)
		and Duel.SelectYesNo(tp,aux.Stringid(id,2)) then
		Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_SPSUMMON)
		local spg=Duel.SelectMatchingCard(tp,aux.NecroValleyFilter(s.spfilter),tp,LOCATION_HAND+LOCATION_DECK+LOCATION_GRAVE,0,1,1,nil,e,tp)
		local tc=spg:GetFirst()
		if tc and Duel.SpecialSummon(tc,0,tp,1-tp,false,false,POS_FACEUP)>0 then
			s.negate_name_turn(c,tp,tc:GetCode())
			if tc:IsCode(9990) then
				Era.Trigger(c,"caress_master",tc,0,c,tp)
			elseif not tc:IsCode(id) then
				Era.Trigger(c,"caress_target",tc,0,c,tp)
			end
		end
	end
	--If activated during opponent's turn, lock Extra Deck SS to Graydle for rest of turn
	if Duel.GetTurnPlayer()~=tp then
		local lock=Effect.CreateEffect(c)
		lock:SetType(EFFECT_TYPE_FIELD)
		lock:SetProperty(EFFECT_FLAG_PLAYER_TARGET)
		lock:SetCode(EFFECT_CANNOT_SPECIAL_SUMMON)
		lock:SetTargetRange(1,0)
		lock:SetTarget(function(_,sc) return sc:IsLocation(LOCATION_EXTRA) and not sc:IsSetCard(SET_GRAYDLE) end)
		lock:SetReset(RESET_PHASE+PHASE_END)
		Duel.RegisterEffect(lock,tp)
	end
end
function s.lvop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	if not c:IsFaceup() or not c:IsRelateToEffect(e) then return end
	local lv=Duel.AnnounceLevel(tp,1,12,c:GetLevel())
	local e1=Effect.CreateEffect(c)
	e1:SetType(EFFECT_TYPE_SINGLE)
	e1:SetCode(EFFECT_CHANGE_LEVEL)
	e1:SetValue(lv)
	e1:SetReset(RESET_EVENT+RESETS_STANDARD_DISABLE)
	c:RegisterEffect(e1)
end
function s.sctg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.IsExistingMatchingCard(Card.IsSynchroSummonable,tp,LOCATION_EXTRA,0,1,nil,nil) end
	Duel.SetOperationInfo(0,CATEGORY_SPECIAL_SUMMON,nil,1,tp,LOCATION_EXTRA)
end
function s.scop(e,tp,eg,ep,ev,re,r,rp)
	local g=Duel.GetMatchingGroup(Card.IsSynchroSummonable,tp,LOCATION_EXTRA,0,nil,nil)
	if #g>0 then
		Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_SPSUMMON)
		local sc=g:Select(tp,1,1,nil):GetFirst()
		Duel.SynchroSummon(tp,sc,nil)
	end
end
