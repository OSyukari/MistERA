--39603 パラサイト・エクシーズ (Parasite Xyz)
local s,id=GetID()
function s.initial_effect(c)
	--① Special Summon from hand if you control a Female monster
	local e1=Effect.CreateEffect(c)
	e1:SetDescription(aux.Stringid(id,0))
	e1:SetCategory(CATEGORY_SPECIAL_SUMMON)
	e1:SetType(EFFECT_TYPE_IGNITION)
	e1:SetRange(LOCATION_HAND)
	e1:SetCountLimit(1,id)
	e1:SetCondition(s.spcon)
	e1:SetTarget(s.sptg)
	e1:SetOperation(s.spop)
	c:RegisterEffect(e1)
	--② On Normal/Special Summon: reveal Female Xyz in EX matching another monster's Level, copy Race/Attr/Rank & align Levels, then optionally Xyz Summon
	local e2=Effect.CreateEffect(c)
	e2:SetDescription(aux.Stringid(id,1))
	e2:SetCategory(CATEGORY_SPECIAL_SUMMON)
	e2:SetType(EFFECT_TYPE_SINGLE+EFFECT_TYPE_TRIGGER_O)
	e2:SetProperty(EFFECT_FLAG_DELAY)
	e2:SetCode(EVENT_SUMMON_SUCCESS)
	e2:SetCountLimit(1,id+100000)
	e2:SetTarget(s.xyztg)
	e2:SetOperation(s.xyzop)
	c:RegisterEffect(e2)
	local e2b=e2:Clone()
	e2b:SetCode(EVENT_SPSUMMON_SUCCESS)
	c:RegisterEffect(e2b)
	--③ Used as Xyz Material: grant one-shot trigger to the Xyz Monster (attached cards cannot start chains in ygopro-core)
	local e3=Effect.CreateEffect(c)
	e3:SetType(EFFECT_TYPE_SINGLE+EFFECT_TYPE_CONTINUOUS)
	e3:SetProperty(EFFECT_FLAG_EVENT_PLAYER)
	e3:SetCode(EVENT_BE_MATERIAL)
	e3:SetCondition(s.matcon)
	e3:SetOperation(s.matop)
	c:RegisterEffect(e3)
	--End Phase reaction while equipped in S/T Zone
	local er=Effect.CreateEffect(c)
	er:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_CONTINUOUS)
	er:SetCode(EVENT_PHASE+PHASE_END)
	er:SetRange(LOCATION_SZONE)
	er:SetCountLimit(1)
	er:SetCondition(s.reactcon)
	er:SetOperation(s.reactop)
	c:RegisterEffect(er)
end
function s.spcon(e,tp,eg,ep,ev,re,r,rp)
	return Duel.IsExistingMatchingCard(Era.FemaleFilter,tp,LOCATION_MZONE,0,1,nil)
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
function s.matchlevel(c,rk)
	if not c:IsFaceup() or c:IsType(TYPE_LINK) then return false end
	if c:GetLevel()>0 and (c:GetLevel()==rk or c:GetOriginalLevel()==rk) then return true end
	if c:IsType(TYPE_XYZ) and c:GetRank()==rk then return true end
	return false
end
function s.exfilter(c,tp,self)
	return c:IsType(TYPE_XYZ) and Era.IsFemale(c) and c:GetRank()>0
		and Duel.IsExistingMatchingCard(s.matchlevel,tp,LOCATION_MZONE,0,1,self,c:GetRank())
end
function s.xyzfilter(c)
	return c:IsType(TYPE_XYZ) and Era.IsFemale(c) and c:IsXyzSummonable(nil)
end
function s.xyztg(e,tp,eg,ep,ev,re,r,rp,chk)
	local c=e:GetHandler()
	if chk==0 then return c:IsFaceup() and c:IsLocation(LOCATION_MZONE)
		and Duel.IsExistingMatchingCard(s.exfilter,tp,LOCATION_EXTRA,0,1,nil,tp,c) end
end
function s.xyzop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	if not c:IsRelateToEffect(e) or not c:IsFaceup() then return end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_CONFIRM)
	local sc=Duel.SelectMatchingCard(tp,s.exfilter,tp,LOCATION_EXTRA,0,1,1,nil,tp,c):GetFirst()
	if not sc then return end
	Duel.ConfirmCards(1-tp,sc)
	local rk=sc:GetRank()
	local reset=RESET_EVENT+RESETS_STANDARD+RESET_PHASE+PHASE_END
	local e1=Effect.CreateEffect(c)
	e1:SetType(EFFECT_TYPE_SINGLE)
	e1:SetCode(EFFECT_CHANGE_RACE)
	e1:SetValue(sc:GetRace())
	e1:SetReset(reset)
	c:RegisterEffect(e1)
	local e2=Effect.CreateEffect(c)
	e2:SetType(EFFECT_TYPE_SINGLE)
	e2:SetCode(EFFECT_CHANGE_ATTRIBUTE)
	e2:SetValue(sc:GetAttribute())
	e2:SetReset(reset)
	c:RegisterEffect(e2)
	local g=Duel.GetMatchingGroup(function(tc) return tc:IsFaceup() and tc:GetLevel()>0 end,tp,LOCATION_MZONE,0,nil)
	for tc in aux.Next(g) do
		local elv=Effect.CreateEffect(c)
		elv:SetType(EFFECT_TYPE_SINGLE)
		elv:SetCode(EFFECT_CHANGE_LEVEL)
		elv:SetValue(rk)
		elv:SetReset(reset)
		tc:RegisterEffect(elv)
	end
	Duel.AdjustAll()
	local sg=Duel.GetMatchingGroup(s.xyzfilter,tp,LOCATION_EXTRA,0,nil)
	if #sg>0 and Duel.SelectYesNo(tp,aux.Stringid(id,3)) then
		Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_SPSUMMON)
		local xyz=sg:Select(tp,1,1,nil):GetFirst()
		if xyz then Duel.XyzSummon(tp,xyz,nil) end
	end
end
function s.eqhost(c)
	return c:IsFaceup() and c:IsType(TYPE_XYZ) and Era.IsFemale(c)
end
function s.matcon(e,tp,eg,ep,ev,re,r,rp)
	return r&REASON_XYZ~=0
end
function s.matop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	local xyz=c:GetReasonCard()
	if not xyz then return end
	local ge=Effect.CreateEffect(c)
	ge:SetDescription(aux.Stringid(id,2))
	ge:SetCategory(CATEGORY_EQUIP)
	ge:SetType(EFFECT_TYPE_SINGLE+EFFECT_TYPE_TRIGGER_O)
	ge:SetProperty(EFFECT_FLAG_DELAY)
	ge:SetCode(EVENT_SPSUMMON_SUCCESS)
	ge:SetCondition(function(te) return te:GetHandler():IsSummonType(SUMMON_TYPE_XYZ) end)
	ge:SetTarget(s.eqtg)
	ge:SetOperation(s.eqop)
	ge:SetReset(RESET_EVENT+RESETS_STANDARD)
	xyz:RegisterEffect(ge,true)
end
function s.eqtg(e,tp,eg,ep,ev,re,r,rp,chk)
	local c=e:GetOwner()
	if chk==0 then return Duel.GetLocationCount(tp,LOCATION_SZONE)>0
		and c:IsLocation(LOCATION_OVERLAY+LOCATION_GRAVE)
		and Duel.IsExistingMatchingCard(s.eqhost,tp,LOCATION_MZONE,0,1,nil) end
	Duel.SetOperationInfo(0,CATEGORY_EQUIP,c,1,0,0)
end
function s.eqop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetOwner()
	if not c:IsLocation(LOCATION_OVERLAY+LOCATION_GRAVE) or Duel.GetLocationCount(tp,LOCATION_SZONE)<=0 then return end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_EQUIP)
	local tc=Duel.SelectMatchingCard(tp,s.eqhost,tp,LOCATION_MZONE,0,1,1,nil):GetFirst()
	if not tc or not Duel.Equip(tp,c,tc) then return end
	local reset=RESET_EVENT+RESETS_STANDARD
	local e1=Effect.CreateEffect(c)
	e1:SetType(EFFECT_TYPE_SINGLE)
	e1:SetCode(EFFECT_EQUIP_LIMIT)
	e1:SetProperty(EFFECT_FLAG_CANNOT_DISABLE)
	e1:SetValue(function(_,m) return m==tc end)
	e1:SetReset(reset)
	c:RegisterEffect(e1)
	local e2=Effect.CreateEffect(c)
	e2:SetType(EFFECT_TYPE_EQUIP)
	e2:SetCode(EFFECT_UPDATE_ATTACK)
	e2:SetValue(500)
	e2:SetReset(reset)
	c:RegisterEffect(e2)
	local e3=e2:Clone()
	e3:SetCode(EFFECT_UPDATE_DEFENSE)
	e3:SetValue(300)
	c:RegisterEffect(e3)
	local e4=e2:Clone()
	e4:SetCode(EFFECT_ADD_SETCODE)
	e4:SetValue(SET_PARASITE)
	c:RegisterEffect(e4)
	local e5=Effect.CreateEffect(c)
	e5:SetType(EFFECT_TYPE_EQUIP+EFFECT_TYPE_CONTINUOUS)
	e5:SetProperty(EFFECT_FLAG_IGNORE_IMMUNE)
	e5:SetCode(EFFECT_DESTROY_REPLACE)
	e5:SetTarget(s.reptg)
	e5:SetOperation(s.repop)
	e5:SetReset(reset)
	c:RegisterEffect(e5)
	Era.AddXyzMaterial(tc,tp,1)
	Era.Trigger(c,"equip",tc)
end
function s.reptg(e,tp,eg,ep,ev,re,r,rp,chk)
	local c=e:GetHandler()
	if chk==0 then return c:IsDestructable(e) and not c:IsStatus(STATUS_DESTROY_CONFIRMED) end
	return true
end
function s.repop(e,tp,eg,ep,ev,re,r,rp)
	Duel.Destroy(e:GetHandler(),REASON_EFFECT+REASON_REPLACE)
end
function s.reactcon(e)
	local ec=e:GetHandler():GetEquipTarget()
	return ec and ec:IsFaceup()
end
function s.reactop(e,tp)
	local c=e:GetHandler()
	local ec=c:GetEquipTarget()
	if ec then Era.Trigger(c,"reaction",ec) end
end
