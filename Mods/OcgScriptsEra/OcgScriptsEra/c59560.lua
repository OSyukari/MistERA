-- Anusphere - Seedbed Princess
local s,id,tokenId=c59560,59560,159560
function s.initial_effect(c)
	c:EnableReviveLimit()
	aux.AddSynchroProcedure(c,function(tc) return tc:IsSetCard(SET_ANUSPHERE) and tc:GetLevel()<=7 end,
		aux.NonTuner(Era.IsFemale),1)
	c:SetUniqueOnField(1,1,id,LOCATION_ONFIELD)
	local search=Effect.CreateEffect(c)
	search:SetType(EFFECT_TYPE_IGNITION)
	search:SetRange(LOCATION_MZONE)
	search:SetCountLimit(1,id)
	search:SetCategory(CATEGORY_SEARCH+CATEGORY_TOHAND+CATEGORY_TODECK)
	search:SetCost(s.cost)
	search:SetTarget(s.searchtg)
	search:SetOperation(s.search)
	c:RegisterEffect(search)
	local copy=Effect.CreateEffect(c)
	copy:SetType(EFFECT_TYPE_SINGLE+EFFECT_TYPE_TRIGGER_O)
	copy:SetCode(EVENT_SPSUMMON_SUCCESS)
	copy:SetProperty(EFFECT_FLAG_DELAY)
	copy:SetCountLimit(1,id+1000000)
	copy:SetCategory(CATEGORY_REMOVE+CATEGORY_TOKEN+CATEGORY_SPECIAL_SUMMON)
	copy:SetCondition(function(e) return e:GetHandler():IsPreviousLocation(LOCATION_GRAVE) end)
	copy:SetTarget(s.copytg)
	copy:SetOperation(s.copy)
	c:RegisterEffect(copy)
	local direct=Effect.CreateEffect(c)
	direct:SetType(EFFECT_TYPE_FIELD)
	direct:SetRange(LOCATION_MZONE)
	direct:SetCode(EFFECT_DIRECT_ATTACK)
	direct:SetTargetRange(0,LOCATION_MZONE)
	direct:SetTarget(function(_,tc) return Era.IsFemale(tc) end)
	c:RegisterEffect(direct)
	local half=Effect.CreateEffect(c)
	half:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_CONTINUOUS)
	half:SetRange(LOCATION_MZONE)
	half:SetCode(EVENT_ATTACK_ANNOUNCE)
	half:SetOperation(s.halve)
	c:RegisterEffect(half)
end
function s.cost(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return e:GetHandler():IsReleasable() end
	Duel.Release(e:GetHandler(),REASON_COST)
end
function s.genderless(tc)
	return tc:IsType(TYPE_MONSTER) and not Era.IsGendered(tc) and tc:IsAbleToHand()
end
function s.searchtg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.IsExistingMatchingCard(s.genderless,tp,LOCATION_DECK,0,1,nil) end
	Duel.SetOperationInfo(0,CATEGORY_TOHAND,nil,1,tp,LOCATION_DECK)
end
function s.search(e,tp)
	local g=Duel.GetMatchingGroup(s.genderless,tp,LOCATION_DECK,0,nil)
	if #g==0 then return end
	local chosen=g:RandomSelect(tp,1)
	if Duel.SendtoHand(chosen,nil,REASON_EFFECT)==0 or not chosen:GetFirst():IsLocation(LOCATION_HAND) then return end
	Duel.ConfirmCards(1-tp,chosen)
	Duel.BreakEffect()
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_TODECK)
	local back=Duel.SelectMatchingCard(tp,Card.IsAbleToDeck,tp,LOCATION_HAND,0,1,1,nil)
	Duel.SendtoDeck(back,nil,SEQ_DECKSHUFFLE,REASON_EFFECT)
end
function s.victim(tc)
	return tc:IsType(TYPE_MONSTER) and Era.IsFemale(tc) and tc:IsAbleToRemove()
end
function s.canSummon(tp)
	return Duel.GetLocationCount(1-tp,LOCATION_MZONE)>0
		and Duel.IsPlayerCanSpecialSummonMonster(tp,tokenId,SET_SEEDBED,TYPE_MONSTER+TYPE_NORMAL+TYPE_TOKEN,
			50,0,1,RACE_FIEND,ATTRIBUTE_DARK,POS_FACEUP_DEFENSE,1-tp)
end
function s.copytg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return s.canSummon(tp)
		and Duel.IsExistingMatchingCard(s.victim,tp,0,LOCATION_DECK+LOCATION_EXTRA,1,nil) end
	Duel.SetOperationInfo(0,CATEGORY_REMOVE,nil,1,1-tp,LOCATION_DECK+LOCATION_EXTRA)
	Duel.SetOperationInfo(0,CATEGORY_TOKEN,nil,1,1-tp,0)
	Duel.SetOperationInfo(0,CATEGORY_SPECIAL_SUMMON,nil,1,1-tp,0)
end
function s.copy(e,tp)
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_REMOVE)
	local tc=Duel.SelectMatchingCard(tp,s.victim,tp,0,LOCATION_DECK+LOCATION_EXTRA,1,1,nil):GetFirst()
	if not tc then return end
	local origin,owner,gender=Era.CopyIdentity(tc)
	if Duel.Remove(tc,POS_FACEUP,REASON_EFFECT)==0 or not tc:IsLocation(LOCATION_REMOVED) then return end
	Era.Trigger(e:GetHandler(),"seedbed_copy",tc,300,tc)
	if not s.canSummon(tp) then return end
	local token=Duel.CreateToken(1-tp,tokenId)
	Era.SetStoredCharacter(token,token,origin,owner,gender)
	-- The changed name replaces the token's native set membership.
	for _,code in ipairs({EFFECT_ADD_SETCODE,EFFECT_CANNOT_BE_FUSION_MATERIAL,EFFECT_CANNOT_BE_SYNCHRO_MATERIAL,
			EFFECT_CANNOT_BE_XYZ_MATERIAL,EFFECT_CANNOT_BE_LINK_MATERIAL}) do
		local effect=Effect.CreateEffect(token)
		effect:SetType(EFFECT_TYPE_SINGLE)
		effect:SetProperty(EFFECT_FLAG_CANNOT_DISABLE+EFFECT_FLAG_UNCOPYABLE)
		effect:SetCode(code)
		effect:SetValue(code==EFFECT_ADD_SETCODE and SET_SEEDBED or 1)
		Era.RegisterTokenEffect(token,effect)
	end
	Duel.SpecialSummon(token,0,tp,1-tp,false,false,POS_FACEUP_DEFENSE)
end
function s.halve(e,tp)
	local tc=Duel.GetAttacker()
	if not tc or not tc:IsControler(1-tp) or Duel.GetAttackTarget() or not Era.IsFemale(tc) then return end
	local atk=Effect.CreateEffect(e:GetHandler())
	atk:SetType(EFFECT_TYPE_SINGLE)
	atk:SetCode(EFFECT_SET_ATTACK_FINAL)
	atk:SetValue(math.ceil(tc:GetAttack()/2))
	atk:SetReset(RESET_EVENT+RESETS_STANDARD+RESET_PHASE+PHASE_DAMAGE+PHASE_BATTLE)
	tc:RegisterEffect(atk)
end
