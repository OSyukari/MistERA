--39602 パラサイト・シンクロン (Parasite Synchron)
local s,id=GetID()
function s.initial_effect(c)
	--Can be treated as a non-Tuner
	local e0=Effect.CreateEffect(c)
	e0:SetType(EFFECT_TYPE_SINGLE)
	e0:SetProperty(EFFECT_FLAG_SINGLE_RANGE)
	e0:SetRange(LOCATION_MZONE)
	e0:SetCode(EFFECT_NONTUNER)
	e0:SetValue(s.tnval)
	c:RegisterEffect(e0)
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
	--② On Normal/Special Summon: modulate Level/Race/Attribute from Female Synchro in EX & optionally Synchro Summon
	local e2=Effect.CreateEffect(c)
	e2:SetDescription(aux.Stringid(id,1))
	e2:SetCategory(CATEGORY_SPECIAL_SUMMON)
	e2:SetType(EFFECT_TYPE_SINGLE+EFFECT_TYPE_TRIGGER_O)
	e2:SetProperty(EFFECT_FLAG_DELAY)
	e2:SetCode(EVENT_SUMMON_SUCCESS)
	e2:SetCountLimit(1,id+100000)
	e2:SetTarget(s.lvltg)
	e2:SetOperation(s.lvlop)
	c:RegisterEffect(e2)
	local e2b=e2:Clone()
	e2b:SetCode(EVENT_SPSUMMON_SUCCESS)
	c:RegisterEffect(e2b)
	--③ Sent to GY as Synchro Material: equip self from GY to 1 Female Synchro Monster you control
	local e3=Effect.CreateEffect(c)
	e3:SetDescription(aux.Stringid(id,2))
	e3:SetCategory(CATEGORY_EQUIP)
	e3:SetType(EFFECT_TYPE_SINGLE+EFFECT_TYPE_TRIGGER_O)
	e3:SetProperty(EFFECT_FLAG_DELAY)
	e3:SetCode(EVENT_BE_MATERIAL)
	e3:SetCondition(s.eqcon)
	e3:SetTarget(s.eqtg)
	e3:SetOperation(s.eqop)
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
function s.tnval(e,sc)
	return e:GetHandler():IsControler(sc:GetControler())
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
function s.otherfilter(c,lv)
	return c:IsFaceup() and c:GetLevel()>0 and c:GetLevel()<lv
end
function s.exfilter(c,tp,self)
	return c:IsType(TYPE_SYNCHRO) and Era.IsFemale(c) and c:GetLevel()>1
		and Duel.IsExistingMatchingCard(s.otherfilter,tp,LOCATION_MZONE,0,1,self,c:GetLevel())
end
function s.synfilter(c)
	return c:IsType(TYPE_SYNCHRO) and Era.IsFemale(c) and c:IsSynchroSummonable(nil)
end
function s.lvltg(e,tp,eg,ep,ev,re,r,rp,chk)
	local c=e:GetHandler()
	if chk==0 then return c:IsFaceup() and c:IsLocation(LOCATION_MZONE)
		and Duel.IsExistingMatchingCard(s.exfilter,tp,LOCATION_EXTRA,0,1,nil,tp,c) end
end
function s.lvlop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	if not c:IsRelateToEffect(e) or not c:IsFaceup() then return end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_CONFIRM)
	local sc=Duel.SelectMatchingCard(tp,s.exfilter,tp,LOCATION_EXTRA,0,1,1,nil,tp,c):GetFirst()
	if not sc then return end
	Duel.ConfirmCards(1-tp,sc)
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_FACEUP)
	local mc=Duel.SelectMatchingCard(tp,s.otherfilter,tp,LOCATION_MZONE,0,1,1,c,sc:GetLevel()):GetFirst()
	if not mc then return end
	local diff=sc:GetLevel()-mc:GetLevel()
	if diff<=0 then return end
	local reset=RESET_EVENT+RESETS_STANDARD+RESET_DISABLE
	local e1=Effect.CreateEffect(c)
	e1:SetType(EFFECT_TYPE_SINGLE)
	e1:SetCode(EFFECT_CHANGE_LEVEL)
	e1:SetValue(diff)
	e1:SetReset(reset)
	c:RegisterEffect(e1)
	local e2=Effect.CreateEffect(c)
	e2:SetType(EFFECT_TYPE_SINGLE)
	e2:SetCode(EFFECT_CHANGE_RACE)
	e2:SetValue(sc:GetRace())
	e2:SetReset(reset)
	c:RegisterEffect(e2)
	local e3=Effect.CreateEffect(c)
	e3:SetType(EFFECT_TYPE_SINGLE)
	e3:SetCode(EFFECT_CHANGE_ATTRIBUTE)
	e3:SetValue(sc:GetAttribute())
	e3:SetReset(reset)
	c:RegisterEffect(e3)
	Duel.AdjustAll()
	local sg=Duel.GetMatchingGroup(s.synfilter,tp,LOCATION_EXTRA,0,nil)
	if #sg>0 and Duel.SelectYesNo(tp,aux.Stringid(id,3)) then
		Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_SPSUMMON)
		local syn=sg:Select(tp,1,1,nil):GetFirst()
		if syn then Duel.SynchroSummon(tp,syn,nil) end
	end
end
function s.eqhost(c)
	return c:IsFaceup() and c:IsType(TYPE_SYNCHRO) and Era.IsFemale(c)
end
function s.eqcon(e,tp,eg,ep,ev,re,r,rp)
	return r&REASON_SYNCHRO~=0 and e:GetHandler():IsLocation(LOCATION_GRAVE)
end
function s.eqtg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.GetLocationCount(tp,LOCATION_SZONE)>0
		and Duel.IsExistingMatchingCard(s.eqhost,tp,LOCATION_MZONE,0,1,nil) end
	Duel.SetOperationInfo(0,CATEGORY_EQUIP,e:GetHandler(),1,0,0)
end
function s.eqop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	if not c:IsRelateToEffect(e) or not c:IsLocation(LOCATION_GRAVE) or Duel.GetLocationCount(tp,LOCATION_SZONE)<=0 then return end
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
