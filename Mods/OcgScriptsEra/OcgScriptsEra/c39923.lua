-- スレイヴアーマード・オークウォーボス
local s,id=GetID()
function s.initial_effect(c)
	c:EnableReviveLimit()
	aux.AddSynchroProcedure(c,aux.FilterBoolFunction(Card.IsSetCard,SET_ORC),aux.NonTuner(Era.IsFemale),1)
	Era.Orc.battleReaction(c)
	local arousal=Effect.CreateEffect(c)
	arousal:SetType(EFFECT_TYPE_SINGLE)
	arousal:SetProperty(EFFECT_FLAG_SINGLE_RANGE)
	arousal:SetRange(LOCATION_MZONE)
	arousal:SetCode(EFFECT_ERA_AROUSED)
	arousal:SetCondition(s.aroused)
	c:RegisterEffect(arousal)
	local revive=Effect.CreateEffect(c)
	revive:SetDescription(aux.Stringid(id,1))
	revive:SetType(EFFECT_TYPE_IGNITION)
	revive:SetRange(LOCATION_EXTRA)
	revive:SetCategory(CATEGORY_SPECIAL_SUMMON)
	revive:SetCountLimit(1,id)
	revive:SetCondition(s.condition)
	revive:SetCost(s.reveal)
	revive:SetTarget(s.reviveTarget)
	revive:SetOperation(s.revive)
	c:RegisterEffect(revive)
	local destroy=Effect.CreateEffect(c)
	destroy:SetDescription(aux.Stringid(id,2))
	destroy:SetType(EFFECT_TYPE_QUICK_O)
	destroy:SetRange(LOCATION_MZONE)
	destroy:SetCode(EVENT_FREE_CHAIN)
	destroy:SetCategory(CATEGORY_DESTROY+CATEGORY_EQUIP)
	destroy:SetHintTiming(0,TIMINGS_CHECK_MONSTER+TIMING_MAIN_END)
	destroy:SetCountLimit(1,id+100000)
	destroy:SetCondition(function() return Duel.IsMainPhase() end)
	destroy:SetTarget(s.destroyTarget)
	destroy:SetOperation(s.destroy)
	c:RegisterEffect(destroy)
	local shield=Effect.CreateEffect(c)
	shield:SetType(EFFECT_TYPE_SINGLE+EFFECT_TYPE_CONTINUOUS)
	shield:SetProperty(EFFECT_FLAG_SINGLE_RANGE)
	shield:SetRange(LOCATION_MZONE)
	shield:SetCode(EFFECT_DESTROY_REPLACE)
	shield:SetTarget(s.replace)
	c:RegisterEffect(shield)
	local aura=Effect.CreateEffect(c)
	aura:SetType(EFFECT_TYPE_FIELD)
	aura:SetCode(EFFECT_UPDATE_ATTACK)
	aura:SetRange(LOCATION_MZONE)
	aura:SetTargetRange(LOCATION_MZONE,0)
	aura:SetTarget(function(e,tc) return tc:IsSetCard(SET_ORC) end)
	aura:SetValue(s.atk)
	c:RegisterEffect(aura)
end
function s.aroused(e)
	local c=e:GetHandler()
	return not c:GetEquipGroup():IsExists(Era.IsFemale,1,nil)
		and Duel.IsExistingMatchingCard(Era.FemaleFilter,c:GetControler(),LOCATION_MZONE,LOCATION_MZONE,1,nil)
end
function s.tuner(c)
	return c:IsFaceup() and c:IsSetCard(SET_ORC) and c:IsType(TYPE_TUNER)
end
function s.condition(e,tp)
	return Duel.IsExistingMatchingCard(s.tuner,tp,LOCATION_MZONE,0,1,nil)
end
function s.reveal(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return e:GetHandler():IsFacedown() end
	Duel.ConfirmCards(1-tp,e:GetHandler())
end
function s.revivable(c,e,tp)
	return c:IsType(TYPE_MONSTER) and Era.IsFemale(c) and c:IsCanBeSpecialSummoned(e,0,tp,false,false)
end
function s.reviveTarget(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.GetLocationCount(tp,LOCATION_MZONE)>0
		and Duel.IsExistingMatchingCard(s.revivable,tp,0,LOCATION_GRAVE,1,nil,e,tp) end
	Duel.SetOperationInfo(0,CATEGORY_SPECIAL_SUMMON,nil,1,1-tp,LOCATION_GRAVE)
end
function s.revive(e,tp)
	local c=e:GetHandler()
	if Duel.GetLocationCount(tp,LOCATION_MZONE)<=0 then return end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_SPSUMMON)
	local tc=Duel.SelectMatchingCard(tp,aux.NecroValleyFilter(s.revivable),tp,0,LOCATION_GRAVE,1,1,nil,e,tp):GetFirst()
	if tc and Duel.SpecialSummon(tc,0,tp,tp,false,false,POS_FACEUP)>0 then
		Era.SetStatus(tc,ERA_FLAG_NAKED)
		Era.GrantTouch(tc)
		Era.Trigger(c,"revive",tc,0,c,tp)
	end
end
function s.destroyTarget(e,tp,eg,ep,ev,re,r,rp,chk)
	local g=Duel.GetMatchingGroup(aux.TRUE,tp,0,LOCATION_MZONE,nil)
	if chk==0 then return #g>0 end
	-- The ERB snapshots arousal before destruction can remove its only source.
	e:SetLabel(Era.IsAroused(e:GetHandler()) and 1 or 0)
	Duel.SetOperationInfo(0,CATEGORY_DESTROY,g,1,0,0)
end
function s.destroy(e,tp)
	local c=e:GetHandler()
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_DESTROY)
	local tc=Duel.SelectMatchingCard(tp,aux.TRUE,tp,0,LOCATION_MZONE,1,1,nil):GetFirst()
	if not tc then return end
	local code=tc:GetCode()
	if Duel.Destroy(tc,REASON_EFFECT)==0 or e:GetLabel()==0 or not c:IsRelateToEffect(e)
		or not c:IsFaceup() or Duel.GetLocationCount(tp,LOCATION_SZONE)<=0 then return end
	Duel.BreakEffect()
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_EQUIP)
	local armor=Duel.SelectMatchingCard(tp,aux.NecroValleyFilter(Card.IsCode),tp,0,LOCATION_GRAVE,1,1,nil,code):GetFirst()
	if not armor or not Duel.Equip(tp,armor,c) then return end
	local limit=Effect.CreateEffect(c)
	limit:SetType(EFFECT_TYPE_SINGLE)
	limit:SetCode(EFFECT_EQUIP_LIMIT)
	limit:SetProperty(EFFECT_FLAG_CANNOT_DISABLE)
	limit:SetValue(function(e,tc) return tc==e:GetOwner() end)
	limit:SetReset(RESET_EVENT+RESETS_STANDARD)
	armor:RegisterEffect(limit)
	armor:RegisterFlagEffect(id,RESET_EVENT+RESETS_STANDARD,0,1,c:GetFieldID())
	if Era.IsFemale(armor) then Era.Trigger(c,"equip",armor,0,c,tp) end
end
function s.armor(tc,fid)
	return tc:GetFlagEffectLabel(id)==fid and tc:IsAbleToGrave()
		and not tc:IsStatus(STATUS_DESTROY_CONFIRMED)
end
function s.replace(e,tp,eg,ep,ev,re,r,rp,chk)
	local c=e:GetHandler()
	local g=c:GetEquipGroup():Filter(s.armor,nil,c:GetFieldID())
	if chk==0 then return not c:IsReason(REASON_REPLACE) and c:IsReason(REASON_BATTLE+REASON_EFFECT) and #g>0 end
	if #g==0 or not Duel.SelectEffectYesNo(tp,c,96) then return false end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_TOGRAVE)
	return Duel.SendtoGrave(g:Select(tp,1,1,nil),REASON_EFFECT+REASON_REPLACE)>0
end
function s.atk(e)
	return Duel.GetMatchingGroupCount(Era.FemaleFilter,e:GetHandlerPlayer(),LOCATION_ONFIELD,LOCATION_ONFIELD,nil)*300
end
